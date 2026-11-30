namespace OZE.Common.Models
{
    // A doctor the booking forms offer: one with a shift in the bookable window
    public class BookableDoctorResponse
    {
        public int DoctorId { get; set; }
        public string DoctorName { get; set; } = string.Empty;
    }
}
