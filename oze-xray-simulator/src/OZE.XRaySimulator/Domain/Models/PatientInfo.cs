namespace OZE.XRaySimulator.Domain.Models;

public sealed record PatientInfo(
    string? PatientId,
    string? PatientName,
    string? BirthDate,   // yyyy-MM-dd
    string? Sex          // M, F or O
);