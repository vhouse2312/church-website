using Church.Core.Content;
using Church.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

/// <summary>The church's story: founding year and summary (site settings), a timeline and the people in it.</summary>
public sealed class HistoryService(ChurchDbContext db, ContentStore store, SiteSettingsService settings, PageQueries pages)
{
    public static string DuplicatePerson(string name) => $"{name} is already in that list.";

    public async Task<ChurchStory> StoryAsync(CancellationToken cancellationToken)
    {
        var site = await settings.GetAsync(cancellationToken);
        return new ChurchStory(site.FoundedYear, site.HistorySummary, await MilestonesAsync(cancellationToken), await PeopleAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<MilestoneInfo>> MilestonesAsync(CancellationToken cancellationToken) =>
        await db.HistoryMilestones.AsNoTracking()
            .OrderBy(m => m.Year).ThenBy(m => m.Id)
            .Select(m => new MilestoneInfo(m.Id, m.Year, m.Title, m.Details))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<HistoryPersonInfo>> PeopleAsync(CancellationToken cancellationToken) =>
        await db.HistoryPeople.AsNoTracking()
            .OrderBy(p => p.Group).ThenBy(p => p.SortOrder).ThenBy(p => p.Name)
            .Select(p => new HistoryPersonInfo(p.Id, p.Name, p.Group, p.Role, p.Years, p.Bio, p.SortOrder))
            .ToListAsync(cancellationToken);

    /// <summary>Founding year and summary live in site settings (one row, row-version checked).</summary>
    public async Task<SaveOutcome<SiteSettings>> SaveSummaryAsync(int? foundedYear, string? summary, byte[] rowVersion, CancellationToken cancellationToken) =>
        Refresh(await settings.SaveAsync(s => { s.FoundedYear = foundedYear; s.HistorySummary = summary; }, rowVersion, cancellationToken));

    // ---- Timeline ----
    public Task<HistoryMilestone?> GetMilestoneAsync(int id, CancellationToken cancellationToken) =>
        db.HistoryMilestones.AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<CreateOutcome> CreateMilestoneAsync(HistoryMilestone milestone, CancellationToken cancellationToken) =>
        Refresh(await store.CreateAsync(milestone, ImageChange.Keep, null, cancellationToken));

    public async Task<SaveOutcome<HistoryMilestone>> UpdateMilestoneAsync(int id, byte[] rowVersion, Action<HistoryMilestone> apply, CancellationToken cancellationToken) =>
        Refresh(await store.UpdateAsync(id, rowVersion, apply, ImageChange.Keep, null, cancellationToken));

    public async Task<SaveOutcome<HistoryMilestone>> DeleteMilestoneAsync(int id, byte[] rowVersion, CancellationToken cancellationToken) =>
        Refresh(await store.DeleteAsync<HistoryMilestone>(id, rowVersion, cancellationToken));

    // ---- People ----
    public Task<HistoryPerson?> GetPersonAsync(int id, CancellationToken cancellationToken) =>
        db.HistoryPeople.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<CreateOutcome> CreatePersonAsync(HistoryPerson person, CancellationToken cancellationToken) =>
        Refresh(await store.CreateAsync(person, ImageChange.Keep, DuplicatePerson(person.Name), cancellationToken));

    public async Task<SaveOutcome<HistoryPerson>> UpdatePersonAsync(int id, byte[] rowVersion, Action<HistoryPerson> apply, CancellationToken cancellationToken)
    {
        const string duplicate = "duplicate-person";
        var name = "";
        var outcome = Refresh(await store.UpdateAsync<HistoryPerson>(id, rowVersion, p => { apply(p); name = p.Name; }, ImageChange.Keep, duplicate, cancellationToken));
        return outcome.Errors.Contains(duplicate) ? SaveOutcome<HistoryPerson>.Failed(DuplicatePerson(name)) : outcome;
    }

    public async Task<SaveOutcome<HistoryPerson>> DeletePersonAsync(int id, byte[] rowVersion, CancellationToken cancellationToken) =>
        Refresh(await store.DeleteAsync<HistoryPerson>(id, rowVersion, cancellationToken));

    /// <summary>The About menu and sitemap show Our story only when there is history, so clear their cache after a change.</summary>
    private T Refresh<T>(T outcome)
    {
        pages.Invalidate();
        return outcome;
    }
}
