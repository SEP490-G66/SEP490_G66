using Microsoft.AspNetCore.Identity;

namespace OZE.Domain.Entities
{
    public class ApplicationUser : IdentityUser
    {
        public DateTimeOffset CreatedAt { get; set; }

        public virtual Patient? Patient { get; set; }
        public virtual StaffProfile? StaffProfile { get; set; }
        // Family members this account books for (Patient.ManagedByUserId)
        public virtual ICollection<Patient> ManagedPatients { get; set; } = new List<Patient>();
    }
}
