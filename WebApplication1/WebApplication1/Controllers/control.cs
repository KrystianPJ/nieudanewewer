using ClinicAdoNet.API.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;

namespace ClinicAdoNet.API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AppointmentsController : ControllerBase
    {
        private readonly string _connectionString;

        public AppointmentsController(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection") 
                ?? throw new InvalidOperationException("Connection string is missing.");
        }

        [HttpGet]
        public async Task<IActionResult> GetAppointments([FromQuery] string? status, [FromQuery] string? patientLastName)
        {
            var appointments = new List<AppointmentListDto>();
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var query = """
                SELECT a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, 
                       p.FirstName + N' ' + p.LastName AS PatientFullName, p.Email AS PatientEmail
                FROM dbo.Appointments a
                JOIN dbo.Patients p ON p.IdPatient = a.IdPatient
                WHERE (@Status IS NULL OR a.Status = @Status)
                  AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
                ORDER BY a.AppointmentDate;
                """;

            await using var command = new SqlCommand(query, connection);
            command.Parameters.Add("@Status", SqlDbType.NVarChar).Value = (object?)status ?? DBNull.Value;
            command.Parameters.Add("@PatientLastName", SqlDbType.NVarChar).Value = (object?)patientLastName ?? DBNull.Value;

            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                appointments.Add(new AppointmentListDto
                {
                    IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                    AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                    Status = reader.GetString(reader.GetOrdinal("Status")),
                    Reason = reader.GetString(reader.GetOrdinal("Reason")),
                    PatientFullName = reader.GetString(reader.GetOrdinal("PatientFullName")),
                    PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail"))
                });
            }
            return Ok(appointments);
        }

        [HttpGet("{idAppointment}")]
        public async Task<IActionResult> GetAppointment(int idAppointment)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var query = """
                SELECT a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, a.InternalNotes, a.CreatedAt,
                       p.Email AS PatientEmail, p.PhoneNumber AS PatientPhone, d.LicenseNumber AS DoctorLicenseNumber
                FROM dbo.Appointments a
                JOIN dbo.Patients p ON a.IdPatient = p.IdPatient
                JOIN dbo.Doctors d ON a.IdDoctor = d.IdDoctor
                WHERE a.IdAppointment = @IdAppointment;
                """;

            await using var command = new SqlCommand(query, connection);
            command.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return NotFound(new ErrorResponseDto { Message = "Appointment not found." });

            var dto = new AppointmentDetailsDto
            {
                IdAppointment = reader.GetInt32(reader.GetOrdinal("IdAppointment")),
                AppointmentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate")),
                Status = reader.GetString(reader.GetOrdinal("Status")),
                Reason = reader.GetString(reader.GetOrdinal("Reason")),
                InternalNotes = reader.IsDBNull(reader.GetOrdinal("InternalNotes")) ? string.Empty : reader.GetString(reader.GetOrdinal("InternalNotes")),
                PatientEmail = reader.GetString(reader.GetOrdinal("PatientEmail")),
                PatientPhone = reader.IsDBNull(reader.GetOrdinal("PatientPhone")) ? string.Empty : reader.GetString(reader.GetOrdinal("PatientPhone")),
                DoctorLicenseNumber = reader.GetString(reader.GetOrdinal("DoctorLicenseNumber")),
                CreatedAt = reader.GetDateTime(reader.GetOrdinal("CreatedAt"))
            };
            return Ok(dto);
        }

        [HttpPost]
        public async Task<IActionResult> CreateAppointment([FromBody] CreateAppointmentRequestDto request)
        {
            if (request.AppointmentDate <= DateTime.Now) return BadRequest(new ErrorResponseDto { Message = "Appointment date must be in the future." });

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var conflictQuery = "SELECT 1 FROM dbo.Appointments WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate AND Status != 'Cancelled'";
            await using var conflictCmd = new SqlCommand(conflictQuery, connection);
            conflictCmd.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = request.IdDoctor;
            conflictCmd.Parameters.Add("@AppointmentDate", SqlDbType.DateTime).Value = request.AppointmentDate;
            
            if (await conflictCmd.ExecuteScalarAsync() != null) return Conflict(new ErrorResponseDto { Message = "Doctor already has an appointment at this time." });

            var insertQuery = """
                INSERT INTO dbo.Appointments (IdPatient, IdDoctor, AppointmentDate, Reason, Status, CreatedAt)
                OUTPUT INSERTED.IdAppointment
                VALUES (@IdPatient, @IdDoctor, @AppointmentDate, @Reason, 'Scheduled', GETDATE());
                """;

            await using var insertCmd = new SqlCommand(insertQuery, connection);
            insertCmd.Parameters.Add("@IdPatient", SqlDbType.Int).Value = request.IdPatient;
            insertCmd.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = request.IdDoctor;
            insertCmd.Parameters.Add("@AppointmentDate", SqlDbType.DateTime).Value = request.AppointmentDate;
            insertCmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 250).Value = request.Reason;

            try
            {
                var newId = (int)await insertCmd.ExecuteScalarAsync();
                return CreatedAtAction(nameof(GetAppointment), new { idAppointment = newId }, request);
            }
            catch (SqlException ex) when (ex.Number == 547) { return BadRequest(new ErrorResponseDto { Message = "Invalid Patient or Doctor ID." }); }
        }

        [HttpPut("{idAppointment}")]
        public async Task<IActionResult> UpdateAppointment(int idAppointment, [FromBody] UpdateAppointmentRequestDto request)
        {
            var allowedStatuses = new[] { "Scheduled", "Completed", "Cancelled" };
            if (!allowedStatuses.Contains(request.Status)) return BadRequest(new ErrorResponseDto { Message = "Invalid status." });

            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var checkQuery = "SELECT Status, AppointmentDate FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
            await using var checkCmd = new SqlCommand(checkQuery, connection);
            checkCmd.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

            await using var reader = await checkCmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return NotFound(new ErrorResponseDto { Message = "Appointment not found." });

            var currentStatus = reader.GetString(reader.GetOrdinal("Status"));
            var currentDate = reader.GetDateTime(reader.GetOrdinal("AppointmentDate"));
            await reader.CloseAsync();

            if (currentStatus == "Completed" && currentDate != request.AppointmentDate) return Conflict(new ErrorResponseDto { Message = "Cannot change the date of a completed appointment." });

            if (currentDate != request.AppointmentDate)
            {
                var conflictQuery = "SELECT 1 FROM dbo.Appointments WHERE IdDoctor = @IdDoctor AND AppointmentDate = @AppointmentDate AND IdAppointment != @IdAppointment AND Status != 'Cancelled'";
                await using var conflictCmd = new SqlCommand(conflictQuery, connection);
                conflictCmd.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = request.IdDoctor;
                conflictCmd.Parameters.Add("@AppointmentDate", SqlDbType.DateTime).Value = request.AppointmentDate;
                conflictCmd.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;
                if (await conflictCmd.ExecuteScalarAsync() != null) return Conflict(new ErrorResponseDto { Message = "Doctor already has an appointment at this time." });
            }

            var updateQuery = """
                UPDATE dbo.Appointments
                SET IdPatient = @IdPatient, IdDoctor = @IdDoctor, AppointmentDate = @AppointmentDate, 
                    Status = @Status, Reason = @Reason, InternalNotes = @InternalNotes
                WHERE IdAppointment = @IdAppointment;
                """;

            await using var updateCmd = new SqlCommand(updateQuery, connection);
            updateCmd.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;
            updateCmd.Parameters.Add("@IdPatient", SqlDbType.Int).Value = request.IdPatient;
            updateCmd.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = request.IdDoctor;
            updateCmd.Parameters.Add("@AppointmentDate", SqlDbType.DateTime).Value = request.AppointmentDate;
            updateCmd.Parameters.Add("@Status", SqlDbType.NVarChar, 50).Value = request.Status;
            updateCmd.Parameters.Add("@Reason", SqlDbType.NVarChar, 250).Value = request.Reason;
            updateCmd.Parameters.Add("@InternalNotes", SqlDbType.NVarChar).Value = (object?)request.InternalNotes ?? DBNull.Value;

            try
            {
                await updateCmd.ExecuteNonQueryAsync();
                return Ok(request);
            }
            catch (SqlException ex) when (ex.Number == 547) { return BadRequest(new ErrorResponseDto { Message = "Invalid Patient or Doctor ID." }); }
        }

        [HttpDelete("{idAppointment}")]
        public async Task<IActionResult> DeleteAppointment(int idAppointment)
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            var checkQuery = "SELECT Status FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
            await using var checkCmd = new SqlCommand(checkQuery, connection);
            checkCmd.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;

            var statusObj = await checkCmd.ExecuteScalarAsync();
            if (statusObj == null) return NotFound(new ErrorResponseDto { Message = "Appointment not found." });
            if (statusObj.ToString() == "Completed") return Conflict(new ErrorResponseDto { Message = "Cannot delete a completed appointment." });

            var deleteQuery = "DELETE FROM dbo.Appointments WHERE IdAppointment = @IdAppointment";
            await using var deleteCmd = new SqlCommand(deleteQuery, connection);
            deleteCmd.Parameters.Add("@IdAppointment", SqlDbType.Int).Value = idAppointment;
            
            await deleteCmd.ExecuteNonQueryAsync();
            return NoContent();
        }
    }
}