using Church.Core.Entities;
using RoleNames = Church.Core.Security.Roles;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Church.Data;

public class ChurchDbContext(DbContextOptions<ChurchDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    /// <summary>Fixed role ids so seeding is stable across migrations.</summary>
    public static readonly IReadOnlyDictionary<string, string> RoleIds = new Dictionary<string, string>
    {
        [RoleNames.Guest] = "0b7f6d1e-0001-4c2a-9a51-5c1d2f0a0001",
        [RoleNames.Member] = "0b7f6d1e-0002-4c2a-9a51-5c1d2f0a0002",
        [RoleNames.AttendanceRecorder] = "0b7f6d1e-0003-4c2a-9a51-5c1d2f0a0003",
        [RoleNames.Finance] = "0b7f6d1e-0004-4c2a-9a51-5c1d2f0a0004",
        [RoleNames.SuperUser] = "0b7f6d1e-0005-4c2a-9a51-5c1d2f0a0005",
        [RoleNames.Pastor] = "0b7f6d1e-0006-4c2a-9a51-5c1d2f0a0006",
        [RoleNames.Administrator] = "0b7f6d1e-0007-4c2a-9a51-5c1d2f0a0007",
    };

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public DbSet<SiteSettings> SiteSettings => Set<SiteSettings>();

    public DbSet<SiteImage> SiteImages => Set<SiteImage>();

    public DbSet<NewsPost> NewsPosts => Set<NewsPost>();

    public DbSet<ChurchEvent> ChurchEvents => Set<ChurchEvent>();

    public DbSet<ScriptureVerse> ScriptureVerses => Set<ScriptureVerse>();

    public DbSet<WeeklyProgram> WeeklyPrograms => Set<WeeklyProgram>();

    public DbSet<SickListEntry> SickListEntries => Set<SickListEntry>();

    public DbSet<GalleryPhoto> GalleryPhotos => Set<GalleryPhoto>();

    public DbSet<SitePage> SitePages => Set<SitePage>();

    public DbSet<VisitorMessage> VisitorMessages => Set<VisitorMessage>();

    public DbSet<PrayerRequest> PrayerRequests => Set<PrayerRequest>();

    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();

    public DbSet<FinanceCategory> FinanceCategories => Set<FinanceCategory>();

    public DbSet<FinanceAccount> FinanceAccounts => Set<FinanceAccount>();

    public DbSet<FinanceMonth> FinanceMonths => Set<FinanceMonth>();

    public DbSet<FinanceEntry> FinanceEntries => Set<FinanceEntry>();

    public DbSet<FinanceBalance> FinanceBalances => Set<FinanceBalance>();

    public DbSet<SampleRecord> SampleRecords => Set<SampleRecord>();

    public DbSet<HistoryMilestone> HistoryMilestones => Set<HistoryMilestone>();

    public DbSet<HistoryPerson> HistoryPeople => Set<HistoryPerson>();

    public DbSet<GivingFund> GivingFunds => Set<GivingFund>();

    public DbSet<Giver> Givers => Set<Giver>();

    public DbSet<Deposit> Deposits => Set<Deposit>();

    public DbSet<Gift> Gifts => Set<Gift>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(user =>
        {
            user.Ignore(u => u.FullName);

            // Identity's default email index is not unique; one account per email is enforced in SQL.
            user.HasIndex(u => u.NormalizedEmail)
                .HasDatabaseName("EmailIndex")
                .IsUnique()
                .HasFilter("[NormalizedEmail] IS NOT NULL");
            user.HasIndex(u => new { u.ApprovalStatus, u.EmailConfirmed });
        });

        builder.Entity<IdentityRole>().HasData(RoleNames.All.Select(name => new IdentityRole
        {
            Id = RoleIds[name],
            Name = name,
            NormalizedName = name.ToUpperInvariant(),
            ConcurrencyStamp = RoleIds[name],
        }));

        builder.Entity<AuditEntry>(audit =>
        {
            audit.HasIndex(a => new { a.EntityType, a.EntityKey, a.Field, a.UtcTime });
            audit.HasIndex(a => a.UtcTime);
        });

        builder.Entity<SiteSettings>(settings =>
        {
            settings.Property(s => s.Id).ValueGeneratedNever();
            settings.ToTable(t => t.HasCheckConstraint("CK_SiteSettings_Singleton", "[Id] = 1"));
            settings.HasData(new SiteSettings { Id = Core.Entities.SiteSettings.SingletonId });
        });

        builder.Entity<SiteImage>(image => image.HasIndex(i => i.SlotKey).IsUnique());

        builder.Entity<NewsPost>(news =>
        {
            news.HasIndex(n => n.RequestId).IsUnique();
            news.HasIndex(n => new { n.IsDraft, n.PublishUtc });
        });

        builder.Entity<ChurchEvent>(ev =>
        {
            ev.HasIndex(e => e.RequestId).IsUnique();
            ev.HasIndex(e => e.StartUtc);
        });

        builder.Entity<ScriptureVerse>(verse =>
        {
            verse.HasIndex(v => v.RequestId).IsUnique();
            verse.HasIndex(v => v.StartDate).IsUnique();
        });

        builder.Entity<SitePage>(page =>
        {
            page.HasIndex(p => p.RequestId).IsUnique();
            page.HasIndex(p => p.Slug).IsUnique();
            page.HasIndex(p => new { p.Section, p.SortOrder });
        });

        builder.Entity<VisitorMessage>(message =>
        {
            message.HasIndex(m => m.RequestId).IsUnique();
            message.HasIndex(m => new { m.HandledUtc, m.CreatedUtc });
        });

        builder.Entity<WeeklyProgram>(program =>
        {
            program.HasIndex(p => p.RequestId).IsUnique();
            program.HasIndex(p => p.ServiceDate).IsUnique();
            program.HasIndex(p => new { p.IsDraft, p.ServiceDate });
        });

        builder.Entity<SickListEntry>(entry =>
        {
            entry.HasIndex(e => e.RequestId).IsUnique();
            entry.HasIndex(e => e.PersonKey).IsUnique().HasFilter("[IsActive] = 1");
            entry.HasIndex(e => new { e.IsActive, e.ReviewOn });
        });

        builder.Entity<GalleryPhoto>(photo =>
        {
            photo.HasIndex(p => p.RequestId).IsUnique();
            photo.HasIndex(p => new { p.SortOrder, p.CreatedUtc });
        });

        builder.Entity<PrayerRequest>(prayer =>
        {
            prayer.HasIndex(p => p.RequestId).IsUnique();
            prayer.HasIndex(p => new { p.Audience, p.CreatedUtc });
            prayer.HasIndex(p => p.SubmittedByUserId);
        });

        builder.Entity<AttendanceRecord>(record =>
        {
            record.HasIndex(r => r.RequestId).IsUnique();
            record.HasIndex(r => new { r.ServiceDate, r.ServiceName }).IsUnique();
        });

        builder.Entity<FinanceCategory>(category =>
        {
            category.HasIndex(c => c.RequestId).IsUnique();
            // SQL Server treats NULLs as equal here, so top-level names are unique too.
            category.HasIndex(c => new { c.ParentId, c.Name }).IsUnique().HasFilter(null);
            category.HasOne<FinanceCategory>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<FinanceAccount>(account =>
        {
            account.HasIndex(a => a.RequestId).IsUnique();
            account.HasIndex(a => a.Name).IsUnique();
        });

        builder.Entity<FinanceMonth>(month =>
        {
            month.HasIndex(m => m.RequestId).IsUnique();
            month.HasIndex(m => m.Month).IsUnique();
            month.HasIndex(m => new { m.IsPublished, m.Month });
        });

        builder.Entity<FinanceEntry>(entry =>
        {
            entry.Property(e => e.Actual).HasPrecision(12, 2);
            entry.Property(e => e.Budget).HasPrecision(12, 2);
            entry.HasIndex(e => new { e.FinanceMonthId, e.CategoryId }).IsUnique();
            entry.HasOne<FinanceMonth>().WithMany().HasForeignKey(e => e.FinanceMonthId).OnDelete(DeleteBehavior.Cascade);
            entry.HasOne<FinanceCategory>().WithMany().HasForeignKey(e => e.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SampleRecord>(sample => sample.HasIndex(s => new { s.EntityType, s.EntityKey }).IsUnique());

        builder.Entity<HistoryMilestone>(m =>
        {
            m.HasIndex(x => x.RequestId).IsUnique();
            m.HasIndex(x => x.Year);
        });

        builder.Entity<HistoryPerson>(p =>
        {
            p.HasIndex(x => x.RequestId).IsUnique();
            p.HasIndex(x => new { x.Group, x.Name }).IsUnique();
        });

        builder.Entity<GivingFund>(fund =>
        {
            fund.HasIndex(f => f.RequestId).IsUnique();
            fund.HasIndex(f => f.Name).IsUnique();
        });

        builder.Entity<Giver>(giver =>
        {
            giver.HasIndex(g => g.RequestId).IsUnique();
            giver.HasIndex(g => g.EnvelopeNumber).IsUnique().HasFilter("[EnvelopeNumber] IS NOT NULL");
            giver.HasIndex(g => g.Name);
        });

        builder.Entity<Deposit>(deposit =>
        {
            deposit.HasIndex(d => d.RequestId).IsUnique();
            deposit.HasIndex(d => d.DepositDate);
            deposit.Property(d => d.SlipTotal).HasPrecision(12, 2);
        });

        builder.Entity<Gift>(gift =>
        {
            gift.HasIndex(g => g.RequestId).IsUnique();
            gift.HasIndex(g => new { g.GiverId, g.DepositId });
            gift.Property(g => g.Amount).HasPrecision(12, 2);
            gift.HasOne<Deposit>().WithMany().HasForeignKey(g => g.DepositId).OnDelete(DeleteBehavior.Cascade);
            gift.HasOne<Giver>().WithMany().HasForeignKey(g => g.GiverId).OnDelete(DeleteBehavior.Restrict);
            gift.HasOne<GivingFund>().WithMany().HasForeignKey(g => g.FundId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<FinanceBalance>(balance =>
        {
            balance.Property(b => b.Balance).HasPrecision(12, 2);
            balance.HasIndex(b => new { b.FinanceMonthId, b.AccountId }).IsUnique();
            balance.HasOne<FinanceMonth>().WithMany().HasForeignKey(b => b.FinanceMonthId).OnDelete(DeleteBehavior.Cascade);
            balance.HasOne<FinanceAccount>().WithMany().HasForeignKey(b => b.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
