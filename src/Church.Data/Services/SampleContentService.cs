using Church.Core;
using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Core.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Church.Data.Services;

/// <summary>What sample content is in the database: number of records by kind.</summary>
public sealed record SampleContentStatus(IReadOnlyDictionary<string, int> Counts)
{
    public int Total => Counts.Values.Sum();

    public bool IsLoaded => Total > 0;
}

/// <summary>Result of removing sample content: what was removed and what had to stay (used by real data).</summary>
public sealed record SampleRemoval(int Removed, int Kept);

/// <summary>
/// Fills every part of the site with placeholder text and made-up figures (so leaders can see how it will
/// look), and removes exactly those records again before going live. Every record it adds is listed in
/// SampleRecords; real content is never touched. Existing content wins: a sample that would clash with it
/// (same page address, program date, month...) is skipped.
/// </summary>
public sealed class SampleContentService(ChurchDbContext db, ICurrentUser currentUser, TimeProvider clock)
{
    /// <summary>Kinds in the order they are shown and removed (finance months before their categories).</summary>
    public static readonly IReadOnlyList<(string Type, string Label)> Kinds =
    [
        (nameof(NewsPost), "News posts"),
        (nameof(ChurchEvent), "Events"),
        (nameof(SitePage), "Pages"),
        (nameof(WeeklyProgram), "Weekly programs"),
        (nameof(GalleryPhoto), "Gallery photos"),
        (nameof(HistoryMilestone), "Timeline events"),
        (nameof(HistoryPerson), "Church history people"),
        (nameof(SickListEntry), "Sick and shut-in"),
        (nameof(VisitorMessage), "Visitor messages"),
        (nameof(PrayerRequest), "Prayer requests"),
        (nameof(AttendanceRecord), "Attendance counts"),
        (nameof(Deposit), "Giving deposits"),
        (nameof(Giver), "Givers"),
        (nameof(GivingFund), "Giving funds"),
        (nameof(FinanceMonth), "Finance months"),
        (nameof(FinanceAccount), "Bank accounts"),
        (nameof(FinanceCategory), "Finance categories"),
        (nameof(ApplicationUser), "Sample members"),
    ];

    public async Task<SampleContentStatus> StatusAsync(CancellationToken cancellationToken)
    {
        var counts = await db.SampleRecords.AsNoTracking()
            .GroupBy(s => s.EntityType)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        return new SampleContentStatus(counts);
    }

    /// <summary>Adds the sample content. Does nothing if it is already loaded.</summary>
    public async Task<SampleContentStatus> LoadAsync(CancellationToken cancellationToken)
    {
        if (await db.SampleRecords.AnyAsync(cancellationToken))
        {
            return await StatusAsync(cancellationToken);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var settings = await db.SiteSettings.AsNoTracking().SingleAsync(cancellationToken);
        var zone = ChurchTime.Resolve(settings.TimeZoneId);
        var today = ChurchTime.Today(clock, zone);
        var added = new List<(string Type, Func<string> Key)>();
        var pendingChildren = new List<(FinanceCategory Parent, FinanceCategory Line)>();

        void Track<T>(T entity, Func<string> key)
            where T : class
        {
            db.Add(entity);
            added.Add((typeof(T).Name, key));
        }

        T Stamp<T>(T content, DateTime createdUtc)
            where T : EditableContent
        {
            content.CreatedUtc = createdUtc;
            content.CreatedByName = currentUser.UserName;
            content.RequestId = Guid.NewGuid();
            return content;
        }

        // Members first: prayer requests belong to them.
        var members = await AddMembersAsync(now, Track, cancellationToken);

        foreach (var (item, i) in SampleContent.News.Select((n, i) => (n, i)))
        {
            var post = Stamp(new NewsPost
            {
                Title = item.Title,
                Summary = item.Summary,
                Body = SampleContent.Paragraphs(3, i),
                IsPinned = item.Pinned,
                IsDraft = false,
                Visibility = item.Visibility,
                PublishUtc = now.AddDays(-item.DaysAgo),
            }, now.AddDays(-item.DaysAgo));
            Track(post, () => post.Id.ToString(ChurchTime.Culture));
        }

        foreach (var (item, i) in SampleContent.Events.Select((e, i) => (e, i)))
        {
            var date = today.AddDays(item.Day);
            var local = date.ToDateTime(item.AllDay ? TimeOnly.MinValue : new TimeOnly(item.Hour, item.Minute));
            var ev = Stamp(new ChurchEvent
            {
                Title = item.Title,
                Description = SampleContent.Paragraphs(1, i),
                Location = item.Location,
                StartUtc = ChurchTime.ToUtc(local, zone),
                DurationMinutes = item.AllDay ? 0 : item.Minutes,
                AllDay = item.AllDay,
                Recurrence = item.Repeat,
                RepeatUntil = item.Repeat == EventRecurrence.None ? null : today.AddDays(120),
                Visibility = item.Visibility,
            }, now);
            Track(ev, () => ev.Id.ToString(ChurchTime.Culture));
        }

        var slugs = await db.SitePages.Select(p => p.Slug).ToListAsync(cancellationToken);
        foreach (var (item, i) in SampleContent.Pages.Select((p, i) => (p, i)).Where(p => !slugs.Contains(p.p.Slug)))
        {
            var page = Stamp(new SitePage
            {
                Slug = item.Slug,
                Title = item.Title,
                Description = SampleContent.Lorem1[..150].TrimEnd() + ".",
                Body = SampleContent.Paragraphs(4, i),
                Section = item.Section,
                SortOrder = item.Order,
                IsDraft = false,
                Visibility = ContentVisibility.Public,
            }, now);
            Track(page, () => page.Id.ToString(ChurchTime.Culture));
        }

        var sunday = Attendance.MostRecentSunday(today);
        var programDates = await db.WeeklyPrograms.Select(p => p.ServiceDate).ToListAsync(cancellationToken);
        for (var week = -1; week < SampleContent.Sermons.Count - 1; week++)
        {
            var date = sunday.AddDays(-7 * week);
            if (programDates.Contains(date))
            {
                continue;
            }

            var sermon = SampleContent.Sermons[week + 1];
            var program = Stamp(new WeeklyProgram
            {
                ServiceDate = date,
                Title = "Sunday worship",
                Theme = sermon.Theme,
                Speaker = "Rev. Lorem Ipsum",
                OrderOfService = SampleContent.OrderOfService.Replace("Sermon: Pastor", $"Sermon: \"{sermon.Title}\"", StringComparison.Ordinal),
                Announcements = SampleContent.Announcements,
                IsDraft = false,
            }, now);
            Track(program, () => program.Id.ToString(ChurchTime.Culture));
        }

        foreach (var (caption, i) in SampleContent.GalleryCaptions.Select((c, i) => (c, i)))
        {
            var photo = Stamp(new GalleryPhoto { Caption = caption, SortOrder = (i + 1) * 10 }, now);
            Track(photo, () => photo.Id.ToString(ChurchTime.Culture));
        }

        // Church history: skip anyone already listed under the same name in the same list.
        foreach (var (year, title, details) in SampleContent.Milestones)
        {
            var milestone = Stamp(new HistoryMilestone { Year = year, Title = title, Details = details }, now);
            Track(milestone, () => milestone.Id.ToString(ChurchTime.Culture));
        }

        var historyNames = await db.HistoryPeople.Select(p => new { p.Group, p.Name }).ToListAsync(cancellationToken);
        foreach (var (item, i) in SampleContent.HistoryPeople.Select((p, i) => (p, i)))
        {
            if (historyNames.Any(h => h.Group == item.Group && h.Name == item.Name))
            {
                continue;
            }

            var person = Stamp(new HistoryPerson { Group = item.Group, Name = item.Name, Role = item.Role, Years = item.Years, Bio = SampleContent.Paragraphs(1, i), SortOrder = (i + 1) * 10 }, now);
            Track(person, () => person.Id.ToString(ChurchTime.Culture));
        }

        var activeKeys = await db.SickListEntries.Where(e => e.IsActive).Select(e => e.PersonKey).ToListAsync(cancellationToken);
        foreach (var item in SampleContent.SickList)
        {
            var key = SickList.PersonKey(null, item.Name);
            if (activeKeys.Contains(key))
            {
                continue;
            }

            var entry = Stamp(new SickListEntry
            {
                PersonName = item.Name,
                PersonKey = key,
                Kind = item.Kind,
                SendCardsTo = item.CardsTo,
                Note = item.Note,
                ReviewOn = today.AddDays(30),
                IsActive = true,
            }, now);
            Track(entry, () => entry.Id.ToString(ChurchTime.Culture));
        }

        foreach (var item in SampleContent.Messages)
        {
            var email = SampleContent.EmailFor(item.Name.Split(' ')[0], item.Name.Split(' ')[^1]);
            var message = new VisitorMessage
            {
                Kind = item.Kind,
                Name = item.Name,
                Email = email,
                Phone = "(555) 010-0199",
                Message = item.Message,
                VisitDate = item.Kind == MessageKind.PlanVisit ? sunday.AddDays(7) : null,
                PartySize = item.Party,
                CreatedUtc = now.AddDays(-item.DaysAgo),
                RequestId = Guid.NewGuid(),
            };
            Track(message, () => message.Id.ToString(ChurchTime.Culture));
        }

        foreach (var (item, i) in SampleContent.Prayers.Select((p, i) => (p, i)).Where(_ => members.Count > 0))
        {
            var writer = members[i % members.Count];
            var prayer = Stamp(new PrayerRequest
            {
                Subject = item.Subject,
                Body = item.Body,
                Audience = item.Audience,
                ShowName = true,
                SubmittedByUserId = writer.Id,
                SubmittedByName = writer.FullName,
                IsAnswered = item.Answered,
            }, now.AddDays(-item.DaysAgo));
            Track(prayer, () => prayer.Id.ToString(ChurchTime.Culture));
        }

        var services = Attendance.Services(settings.AttendanceServices);
        var since = sunday.AddDays(-7 * 25);
        var counted = await db.AttendanceRecords.Where(r => r.ServiceDate >= since)
            .Select(r => new { r.ServiceDate, r.ServiceName }).ToListAsync(cancellationToken);
        for (var week = 0; week < 26; week++)
        {
            var date = sunday.AddDays(-7 * week);
            foreach (var (service, s) in services.Select((name, s) => (name, s)))
            {
                if (counted.Any(c => c.ServiceDate == date && string.Equals(c.ServiceName, service, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var count = SampleContent.Attendance(s, 26 - week);
                var record = Stamp(new AttendanceRecord
                {
                    ServiceDate = date,
                    ServiceName = service,
                    Count = count,
                    Visitors = s == 0 ? null : (week * 3 + s) % 6,
                }, now);
                Track(record, () => record.Id.ToString(ChurchTime.Culture));
            }
        }

        // Finance: lines and accounts are only added when the church has none yet; months that already
        // exist are left alone. The last 12 complete months are published.
        if (!await db.FinanceCategories.AnyAsync(cancellationToken))
        {
            var order = 10;
            foreach (var (name, kind, children) in FinanceRules.StarterCategories)
            {
                var parent = Stamp(new FinanceCategory { Name = name, Kind = kind, SortOrder = order += 10 }, now);
                Track(parent, () => parent.Id.ToString(ChurchTime.Culture));
                var childOrder = 0;
                foreach (var child in children)
                {
                    var line = Stamp(new FinanceCategory { Name = child, Kind = kind, SortOrder = childOrder += 10 }, now);
                    pendingChildren.Add((parent, line));
                }
            }
        }

        if (!await db.FinanceAccounts.AnyAsync(cancellationToken))
        {
            foreach (var (name, i) in SampleContent.Accounts.Select((n, i) => (n, i)))
            {
                var account = Stamp(new FinanceAccount { Name = name, SortOrder = (i + 1) * 10 }, now);
                Track(account, () => account.Id.ToString(ChurchTime.Culture));
            }
        }

        // Parents need ids before their lines can point at them.
        await db.SaveChangesAsync(cancellationToken);
        foreach (var (parent, line) in pendingChildren)
        {
            line.ParentId = parent.Id;
            Track(line, () => line.Id.ToString(ChurchTime.Culture));
        }

        await db.SaveChangesAsync(cancellationToken);

        var categories = await db.FinanceCategories.AsNoTracking().Where(c => c.IsActive).ToListAsync(cancellationToken);
        var leaves = categories.Where(c => !categories.Any(child => child.ParentId == c.Id)).ToList();
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.SortOrder).ThenBy(a => a.Name).ToListAsync(cancellationToken);
        var thisMonth = FinanceRules.MonthOf(today);
        var firstMonth = thisMonth.AddMonths(-12);
        var existingMonths = await db.FinanceMonths.Where(m => m.Month >= firstMonth).Select(m => m.Month).ToListAsync(cancellationToken);
        for (var i = 0; i < 12; i++)
        {
            var month = firstMonth.AddMonths(i);
            if (existingMonths.Contains(month))
            {
                continue;
            }

            var published = now.AddDays(-30 * (12 - i) + 10);
            var financeMonth = Stamp(new FinanceMonth
            {
                Month = month,
                IsPublished = true,
                PublishedUtc = published,
                Note = i == 11 ? "Lorem ipsum: the roof repair was paid from the building fund savings." : null,
            }, published);
            Track(financeMonth, () => financeMonth.Id.ToString(ChurchTime.Culture));
            await db.SaveChangesAsync(cancellationToken);

            foreach (var line in leaves)
            {
                var typical = SampleContent.MonthlyAmounts.GetValueOrDefault(line.Name, 200m);
                var actual = line.Name.Equals("Repairs", StringComparison.OrdinalIgnoreCase) && i == 11
                    ? typical * 12
                    : SampleContent.Amount(typical, i, line.Name);
                db.FinanceEntries.Add(new FinanceEntry { FinanceMonthId = financeMonth.Id, CategoryId = line.Id, Actual = actual, Budget = typical });
            }

            foreach (var (account, a) in accounts.Select((x, a) => (x, a)))
            {
                db.FinanceBalances.Add(new FinanceBalance { FinanceMonthId = financeMonth.Id, AccountId = account.Id, Balance = 15000m * (a + 1) + 550m * i });
            }
        }

        await db.SaveChangesAsync(cancellationToken);

        // Giving: funds only when there are none; givers skip envelope numbers already used;
        // eight weekly deposits (the newest left open), each matching its slip total.
        var fundIds = await db.GivingFunds.AsNoTracking().Where(f => f.IsActive).OrderBy(f => f.SortOrder).Select(f => f.Id).ToListAsync(cancellationToken);
        if (fundIds.Count == 0)
        {
            var newFunds = GivingRules.StarterFunds.Select((name, i) => Stamp(new GivingFund { Name = name, SortOrder = (i + 1) * 10 }, now)).ToList();
            foreach (var fund in newFunds)
            {
                Track(fund, () => fund.Id.ToString(ChurchTime.Culture));
            }

            await db.SaveChangesAsync(cancellationToken);
            fundIds = newFunds.Select(f => f.Id).ToList();
        }

        var envelopes = await db.Givers.Where(g => g.EnvelopeNumber != null).Select(g => g.EnvelopeNumber!).ToListAsync(cancellationToken);
        var sampleGivers = new List<(Giver Giver, decimal Weekly)>();
        foreach (var item in SampleContent.Givers.Where(g => !envelopes.Contains(g.Envelope)))
        {
            var giver = Stamp(new Giver
            {
                Name = item.Name,
                EnvelopeNumber = item.Envelope,
                AddressLine1 = item.Street.Length == 0 ? null : item.Street,
                City = item.Street.Length == 0 ? null : SampleContent.SampleCity,
                State = item.Street.Length == 0 ? null : "ST",
                PostalCode = item.Street.Length == 0 ? null : "00000",
            }, now);
            Track(giver, () => giver.Id.ToString(ChurchTime.Culture));
            sampleGivers.Add((giver, item.Weekly));
        }

        var deposits = new List<Deposit>();
        for (var week = 0; week < 8; week++)
        {
            var deposit = Stamp(new Deposit { DepositDate = sunday.AddDays(-7 * week), IsClosed = week > 0 }, now);
            Track(deposit, () => deposit.Id.ToString(ChurchTime.Culture));
            deposits.Add(deposit);
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var (deposit, week) in deposits.Select((d, w) => (d, w)))
        {
            var total = 0m;
            void Give(int? giverId, int fundId, GiftMethod method, decimal amount, string? check)
            {
                db.Gifts.Add(new Gift { DepositId = deposit.Id, GiverId = giverId, FundId = fundId, Method = method, Amount = amount, CheckNumber = check, RequestId = Guid.NewGuid() });
                total += amount;
            }

            foreach (var ((giver, weekly), i) in sampleGivers.Select((g, i) => (g, i)))
            {
                if ((week + i) % 4 == 3)
                {
                    continue; // nobody gives every single week
                }

                var method = i % 3 == 0 ? GiftMethod.Online : GiftMethod.Check;
                var check = method == GiftMethod.Check ? (1000 + (week * 10) + i).ToString(ChurchTime.Culture) : null;
                Give(giver.Id, fundIds[0], method, weekly, check);
                if (fundIds.Count > 2 && i % 2 == 0)
                {
                    Give(giver.Id, fundIds[(week % (fundIds.Count - 1)) + 1], method, Math.Round(weekly / 5, 0), check);
                }
            }

            Give(null, fundIds.Count > 1 ? fundIds[1] : fundIds[0], GiftMethod.Cash, 85m + (week * 7), null);
            deposit.SlipTotal = total;
        }

        await db.SaveChangesAsync(cancellationToken);

        db.SampleRecords.AddRange(added.Select(a => new SampleRecord { EntityType = a.Type, EntityKey = a.Key(), CreatedUtc = now }));
        await db.SaveChangesAsync(cancellationToken);
        return await StatusAsync(cancellationToken);
    }

    /// <summary>
    /// Removes every sample record. Sample finance lines or bank accounts that real months now use are kept
    /// (and stay listed, so they can be removed later).
    /// </summary>
    public async Task<SampleRemoval> RemoveAsync(CancellationToken cancellationToken)
    {
        var samples = await db.SampleRecords.ToListAsync(cancellationToken);
        foreach (var (type, _) in Kinds)
        {
            var ofType = samples.Where(s => s.EntityType == type).ToList();
            if (ofType.Count == 0)
            {
                continue;
            }

            var keys = ofType.Select(s => s.EntityKey).ToList();
            var ids = keys.Select(k => int.TryParse(k, out var id) ? id : 0).Where(id => id > 0).ToList();
            List<string> left;
            switch (type)
            {
                case nameof(ApplicationUser):
                    db.Users.RemoveRange(await db.Users.Where(u => keys.Contains(u.Id)).ToListAsync(cancellationToken));
                    await db.SaveChangesAsync(cancellationToken);
                    left = await db.Users.Where(u => keys.Contains(u.Id)).Select(u => u.Id).ToListAsync(cancellationToken);
                    break;
                case nameof(FinanceAccount):
                    var usedAccounts = await db.FinanceBalances.Where(b => ids.Contains(b.AccountId)).Select(b => b.AccountId).Distinct().ToListAsync(cancellationToken);
                    left = await RemoveByIdAsync(db.FinanceAccounts, ids.Except(usedAccounts).ToList(), ids, cancellationToken);
                    break;
                case nameof(FinanceCategory):
                    left = await RemoveCategoriesAsync(ids, cancellationToken);
                    break;
                case nameof(Deposit):
                    db.Gifts.RemoveRange(await db.Gifts.Where(g => ids.Contains(g.DepositId)).ToListAsync(cancellationToken));
                    left = await RemoveByIdAsync(db.Deposits, ids, ids, cancellationToken);
                    break;
                case nameof(Giver):
                    var usedGivers = await db.Gifts.Where(g => g.GiverId != null && ids.Contains(g.GiverId.Value)).Select(g => g.GiverId!.Value).Distinct().ToListAsync(cancellationToken);
                    left = await RemoveByIdAsync(db.Givers, ids.Except(usedGivers).ToList(), ids, cancellationToken);
                    break;
                case nameof(GivingFund):
                    var usedFunds = await db.Gifts.Where(g => ids.Contains(g.FundId)).Select(g => g.FundId).Distinct().ToListAsync(cancellationToken);
                    left = await RemoveByIdAsync(db.GivingFunds, ids.Except(usedFunds).ToList(), ids, cancellationToken);
                    break;
                default:
                    left = type switch
                    {
                        nameof(NewsPost) => await RemoveByIdAsync(db.NewsPosts, ids, ids, cancellationToken),
                        nameof(ChurchEvent) => await RemoveByIdAsync(db.ChurchEvents, ids, ids, cancellationToken),
                        nameof(SitePage) => await RemoveByIdAsync(db.SitePages, ids, ids, cancellationToken),
                        nameof(WeeklyProgram) => await RemoveByIdAsync(db.WeeklyPrograms, ids, ids, cancellationToken),
                        nameof(GalleryPhoto) => await RemoveByIdAsync(db.GalleryPhotos, ids, ids, cancellationToken),
                        nameof(HistoryMilestone) => await RemoveByIdAsync(db.HistoryMilestones, ids, ids, cancellationToken),
                        nameof(HistoryPerson) => await RemoveByIdAsync(db.HistoryPeople, ids, ids, cancellationToken),
                        nameof(SickListEntry) => await RemoveByIdAsync(db.SickListEntries, ids, ids, cancellationToken),
                        nameof(VisitorMessage) => await RemoveByIdAsync(db.VisitorMessages, ids, ids, cancellationToken),
                        nameof(PrayerRequest) => await RemoveByIdAsync(db.PrayerRequests, ids, ids, cancellationToken),
                        nameof(AttendanceRecord) => await RemoveByIdAsync(db.AttendanceRecords, ids, ids, cancellationToken),
                        nameof(FinanceMonth) => await RemoveMonthsAsync(ids, cancellationToken),
                        _ => keys,
                    };
                    break;
            }

            db.SampleRecords.RemoveRange(ofType.Where(s => !left.Contains(s.EntityKey)));
            await db.SaveChangesAsync(cancellationToken);
        }

        var kept = await db.SampleRecords.CountAsync(cancellationToken);
        return new SampleRemoval(samples.Count - kept, kept);
    }

    private async Task<List<ApplicationUser>> AddMembersAsync(DateTime now, Action<ApplicationUser, Func<string>> track, CancellationToken cancellationToken)
    {
        var memberRoleId = await db.Roles.Where(r => r.Name == Roles.Member).Select(r => r.Id).SingleAsync(cancellationToken);
        var emails = SampleContent.Members.Select(m => SampleContent.EmailFor(m.First, m.Last).ToUpperInvariant()).ToList();
        var taken = await db.Users.Where(u => emails.Contains(u.NormalizedEmail!)).Select(u => u.NormalizedEmail).ToListAsync(cancellationToken);
        var members = new List<ApplicationUser>();
        foreach (var m in SampleContent.Members)
        {
            var email = SampleContent.EmailFor(m.First, m.Last);
            if (taken.Contains(email.ToUpperInvariant()))
            {
                continue;
            }

            // No password and locked out: nobody can ever sign in as a sample member.
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid().ToString(),
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                EmailConfirmed = true,
                FirstName = m.First,
                LastName = m.Last,
                PhoneNumber = m.Phone,
                ApprovalStatus = ApprovalStatus.Approved,
                CreatedUtc = now,
                ListInDirectory = true,
                DirectoryShowPhone = m.ShowPhone,
                DirectoryShowEmail = m.ShowEmail,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                ConcurrencyStamp = Guid.NewGuid().ToString(),
                LockoutEnabled = true,
                LockoutEnd = new DateTimeOffset(9999, 1, 1, 0, 0, 0, TimeSpan.Zero),
            };
            track(user, () => user.Id);
            db.UserRoles.Add(new IdentityUserRole<string> { UserId = user.Id, RoleId = memberRoleId });
            members.Add(user);
        }

        return members;
    }

    /// <summary>Deletes the rows with the given ids; returns the keys (of <paramref name="all"/>) still in the table.</summary>
    private async Task<List<string>> RemoveByIdAsync<T>(DbSet<T> set, List<int> remove, List<int> all, CancellationToken cancellationToken)
        where T : class
    {
        set.RemoveRange(await set.Where(e => remove.Contains(EF.Property<int>(e, "Id"))).ToListAsync(cancellationToken));
        await db.SaveChangesAsync(cancellationToken);
        var left = await set.Where(e => all.Contains(EF.Property<int>(e, "Id"))).Select(e => EF.Property<int>(e, "Id")).ToListAsync(cancellationToken);
        return left.Select(id => id.ToString(ChurchTime.Culture)).ToList();
    }

    private async Task<List<string>> RemoveMonthsAsync(List<int> ids, CancellationToken cancellationToken)
    {
        // Lines and balances first (the in-memory test database doesn't cascade).
        db.FinanceEntries.RemoveRange(await db.FinanceEntries.Where(e => ids.Contains(e.FinanceMonthId)).ToListAsync(cancellationToken));
        db.FinanceBalances.RemoveRange(await db.FinanceBalances.Where(b => ids.Contains(b.FinanceMonthId)).ToListAsync(cancellationToken));
        return await RemoveByIdAsync(db.FinanceMonths, ids, ids, cancellationToken);
    }

    /// <summary>Lines first, then groups; anything a remaining month uses (or with remaining lines) stays.</summary>
    private async Task<List<string>> RemoveCategoriesAsync(List<int> ids, CancellationToken cancellationToken)
    {
        var used = await db.FinanceEntries.Where(e => ids.Contains(e.CategoryId)).Select(e => e.CategoryId).Distinct().ToListAsync(cancellationToken);
        var lines = await db.FinanceCategories.AsNoTracking().Where(c => ids.Contains(c.Id) && c.ParentId != null).Select(c => c.Id).ToListAsync(cancellationToken);
        await RemoveByIdAsync(db.FinanceCategories, lines.Except(used).ToList(), ids, cancellationToken);
        var groups = await db.FinanceCategories.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && c.ParentId == null && !db.FinanceCategories.Any(child => child.ParentId == c.Id))
            .Select(c => c.Id).ToListAsync(cancellationToken);
        return await RemoveByIdAsync(db.FinanceCategories, groups.Except(used).ToList(), ids, cancellationToken);
    }
}
