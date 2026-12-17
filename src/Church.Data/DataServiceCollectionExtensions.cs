using Church.Core.Abstractions;
using Church.Data.Auditing;
using Church.Data.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Church.Data;

public static class DataServiceCollectionExtensions
{
    public static IServiceCollection AddChurchData(this IServiceCollection services, string connectionString, string photoFolder)
    {
        services.AddScoped<AuditSaveChangesInterceptor>();
        services.AddDbContext<ChurchDbContext>((provider, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(provider.GetRequiredService<AuditSaveChangesInterceptor>()));

        services.AddMemoryCache();
        services.AddSingleton<IPhotoStore>(new FileSystemPhotoStore(photoFolder));
        services.AddSingleton<IImageStore>(new FileSystemImageStore(photoFolder));
        services.AddSingleton<IDocumentStore>(new FileSystemDocumentStore(photoFolder));
        services.AddScoped<SiteImageService>();
        services.AddScoped<ContentStore>();
        services.AddScoped<NewsQueries>();
        services.AddScoped<EventQueries>();
        services.AddScoped<ScriptureQueries>();
        services.AddScoped<PageQueries>();
        services.AddScoped<MessageService>();
        services.AddScoped<ProgramService>();
        services.AddScoped<SickListService>();
        services.AddScoped<GalleryService>();
        services.AddScoped<DirectoryService>();
        services.AddScoped<PrayerService>();
        services.AddScoped<AttendanceService>();
        services.AddScoped<FinanceSetupService>();
        services.AddScoped<FinanceMonthService>();
        services.AddScoped<FinanceReportService>();
        services.AddScoped<SampleContentService>();
        services.AddScoped<SystemCheckService>();
        services.AddScoped<GivingService>();
        services.AddScoped<HistoryService>();
        services.AddScoped<AuditService>();
        services.AddScoped<SiteSettingsService>();
        services.AddScoped<UserAdminService>();
        services.AddScoped<ProfileService>();
        services.AddScoped<RegistrationService>();
        return services;
    }
}
