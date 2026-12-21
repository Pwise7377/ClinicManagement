using Microsoft.EntityFrameworkCore;
using ClinicManagement.App.Models;

namespace ClinicManagement.App.Data;

public class ClinicDbContext : DbContext
{
    // Constructor
    public ClinicDbContext(DbContextOptions<ClinicDbContext> options) : base(options)
    {
    }

    // Wire "OnModelCreating" để EF tự quét
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ClinicDbContext).Assembly);
    }

    // DbSet 20 entities
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<Doctor> Doctors => Set<Doctor>();
    public DbSet<DoctorAvailability> DoctorAvailabilities => Set<DoctorAvailability>();
    public DbSet<InsuranceCard> InsuranceCards => Set<InsuranceCard>();
    public DbSet<InsuranceLevel> InsuranceLevels => Set<InsuranceLevel>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<PatientAllergy> PatientAllergies => Set<PatientAllergy>();
    public DbSet<PatientTier> PatientTiers => Set<PatientTier>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<PrescriptionDetail> PrescriptionDetails => Set<PrescriptionDetail>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<Specialty> Specialties => Set<Specialty>();
    public DbSet<StockEntry> StockEntries => Set<StockEntry>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<VisitService> VisitServices => Set<VisitService>();
    public DbSet<WorkShift> WorkShifts => Set<WorkShift>();

}
