
using System;
using System.ComponentModel.DataAnnotations;

namespace ClinicAdoNet.API.DTOs
{
    public class AppointmentListDto
    {
        public int IdAppointment { get; set; }
        public DateTime AppointmentDate { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string PatientFullName { get; set; } = string.Empty;
        public string PatientEmail { get; set; } = string.Empty;
    }

    public class AppointmentDetailsDto
    {
        public int IdAppointment { get; set; }
        public DateTime AppointmentDate { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string InternalNotes { get; set; } = string.Empty;
        public string PatientEmail { get; set; } = string.Empty;
        public string PatientPhone { get; set; } = string.Empty;
        public string DoctorLicenseNumber { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class CreateAppointmentRequestDto
    {
        [Required]
        public int IdPatient { get; set; }
        [Required]
        public int IdDoctor { get; set; }
        [Required]
        public DateTime AppointmentDate { get; set; }
        [Required, MaxLength(250)]
        public string Reason { get; set; } = string.Empty;
    }

    public class UpdateAppointmentRequestDto
    {
        [Required]
        public int IdPatient { get; set; }
        [Required]
        public int IdDoctor { get; set; }
        [Required]
        public DateTime AppointmentDate { get; set; }
        [Required]
        public string Status { get; set; } = string.Empty;
        [Required, MaxLength(250)]
        public string Reason { get; set; } = string.Empty;
        public string InternalNotes { get; set; } = string.Empty;
    }

    public class ErrorResponseDto
    {
        public string Message { get; set; } = string.Empty;
    }
}