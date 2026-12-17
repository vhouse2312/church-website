using Church.Core.Entities;

namespace Church.Core.Content;

/// <summary>
/// Placeholder text and made-up figures used to show every part of the site before real content is written
/// (Admin â Sample content). Nothing here describes a real church or person: names are invented, phone
/// numbers use the fictional 555-01xx range, and email addresses use example.org.
/// </summary>
public static class SampleContent
{
    public const string EmailDomain = "example.org";

    public const string Lorem1 =
        "Lorem ipsum dolor sit amet, consectetur adipiscing elit, sed do eiusmod tempor incididunt ut labore et dolore magna aliqua. Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris nisi ut aliquip ex ea commodo consequat.";

    public const string Lorem2 =
        "Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore eu fugiat nulla pariatur. Excepteur sint occaecat cupidatat non proident, sunt in culpa qui officia deserunt mollit anim id est laborum.";

    public const string Lorem3 =
        "Sed ut perspiciatis unde omnis iste natus error sit voluptatem accusantium doloremque laudantium, totam rem aperiam, eaque ipsa quae ab illo inventore veritatis et quasi architecto beatae vitae dicta sunt explicabo.";

    public const string Lorem4 =
        "Nemo enim ipsam voluptatem quia voluptas sit aspernatur aut odit aut fugit, sed quia consequuntur magni dolores eos qui ratione voluptatem sequi nesciunt. Neque porro quisquam est, qui dolorem ipsum quia dolor sit amet.";

    /// <summary>A few paragraphs of placeholder text (blank lines between paragraphs).</summary>
    public static string Paragraphs(int count, int start = 0)
    {
        string[] all = [Lorem1, Lorem2, Lorem3, Lorem4];
        return string.Join("\n\n", Enumerable.Range(start, count).Select(i => all[i % all.Length]));
    }

    /// <summary>Invented members for the directory and prayer requests.</summary>
    public static readonly IReadOnlyList<(string First, string Last, string Phone, bool ShowPhone, bool ShowEmail)> Members =
    [
        ("Ada", "Lorem", "(555) 010-0101", true, true),
        ("Ben", "Ipsum", "(555) 010-0102", true, false),
        ("Clara", "Dolor", "(555) 010-0103", false, true),
        ("David", "Sitamet", "(555) 010-0104", true, true),
        ("Esther", "Consectetur", "(555) 010-0105", true, false),
        ("Frank", "Adipiscing", "(555) 010-0106", false, false),
        ("Grace", "Elitsed", "(555) 010-0107", true, true),
        ("Henry", "Tempor", "(555) 010-0108", true, false),
    ];

    public static string EmailFor(string first, string last) =>
        $"{first}.{last}@{EmailDomain}".ToLowerInvariant();

    public static readonly IReadOnlyList<(string Title, string Summary, bool Pinned, ContentVisibility Visibility, int DaysAgo)> News =
    [
        ("Welcome to our new website", "Lorem ipsum dolor sit amet: find service times, events, the weekly program and more.", true, ContentVisibility.Public, 1),
        ("Lorem ipsum fellowship dinner", "Consectetur adipiscing elit. Bring a dish to share after morning worship.", false, ContentVisibility.Public, 3),
        ("Vacation Bible School sign-ups", "Ut enim ad minim veniam: children ages 4 to 12 are welcome.", false, ContentVisibility.Public, 6),
        ("Building fund update", "Duis aute irure dolor: thank you for your faithful giving toward the new roof.", false, ContentVisibility.Members, 9),
        ("Choir rehearsal moves to Thursday", "Excepteur sint occaecat cupidatat non proident.", false, ContentVisibility.Public, 14),
        ("Members' meeting notes", "Sed ut perspiciatis unde omnis: a summary of last month's meeting.", false, ContentVisibility.Members, 20),
    ];

    /// <summary>Events: days from today, local start time, minutes, location.</summary>
    public static readonly IReadOnlyList<(string Title, int Day, int Hour, int Minute, int Minutes, bool AllDay, EventRecurrence Repeat, string Location, ContentVisibility Visibility)> Events =
    [
        ("Midweek Bible study", 2, 19, 0, 60, false, EventRecurrence.Weekly, "Fellowship hall", ContentVisibility.Public),
        ("Youth night", 4, 18, 30, 90, false, EventRecurrence.Weekly, "Youth room", ContentVisibility.Public),
        ("Men's prayer breakfast", 5, 8, 0, 90, false, EventRecurrence.None, "Fellowship hall", ContentVisibility.Public),
        ("Community food drive", 6, 0, 0, 0, true, EventRecurrence.None, "Church parking lot", ContentVisibility.Public),
        ("Women's ministry tea", 8, 14, 0, 120, false, EventRecurrence.None, "Fellowship hall", ContentVisibility.Public),
        ("Deacons' meeting", 9, 18, 0, 60, false, EventRecurrence.None, "Church office", ContentVisibility.Members),
        ("Choir rehearsal", 11, 18, 30, 90, false, EventRecurrence.None, "Sanctuary", ContentVisibility.Public),
        ("Fellowship dinner", 13, 13, 0, 120, false, EventRecurrence.None, "Fellowship hall", ContentVisibility.Public),
    ];

    public static readonly IReadOnlyList<(string Slug, string Title, PageSection Section, int Order)> Pages =
    [
        ("our-history", "Our history", PageSection.About, 20),
        ("what-we-believe", "What we believe", PageSection.About, 30),
        ("our-leaders", "Our leaders", PageSection.About, 40),
        ("music-ministry", "Music ministry", PageSection.Ministries, 20),
        ("womens-ministry", "Women's ministry", PageSection.Ministries, 30),
        ("mens-ministry", "Men's ministry", PageSection.Ministries, 40),
        ("outreach", "Community outreach", PageSection.Ministries, 50),
        ("small-groups", "Small groups", PageSection.Connect, 10),
        ("serve", "Serve with us", PageSection.Connect, 20),
    ];

    public static readonly IReadOnlyList<(string Name, SickListKind Kind, string? CardsTo, string? Note)> SickList =
    [
        ("Mother Lorem Ipsum", SickListKind.ShutIn, "1 Sample Street, Anytown", "Loves a phone call on Sunday afternoons."),
        ("Brother Dolor Sitamet", SickListKind.Sick, null, "Home now and resting."),
        ("Sister Amet Consectetur", SickListKind.Sick, "Room 12, Sample Care Center", null),
        ("Deacon Elit Tempor", SickListKind.ShutIn, null, null),
    ];

    /// <summary>Made-up church history (the real story is typed under Manage → Church history).</summary>
    public static readonly IReadOnlyList<(int Year, string Title, string Details)> Milestones =
    [
        (1900, "Lorem ipsum: first services held", "Lorem ipsum dolor sit amet, consectetur adipiscing elit. A small group met for worship in a neighbor's home."),
        (1912, "Dolor sit amet: first church building", "Sed do eiusmod tempor incididunt ut labore et dolore magna aliqua."),
        (1948, "Consectetur: the sanctuary is rebuilt", "Ut enim ad minim veniam, quis nostrud exercitation ullamco laboris."),
        (1975, "Adipiscing elit: seventy-fifth anniversary", "Duis aute irure dolor in reprehenderit in voluptate velit esse cillum dolore."),
        (2000, "Tempor incididunt: a new century of ministry", "Excepteur sint occaecat cupidatat non proident, sunt in culpa qui officia."),
    ];

    /// <summary>Made-up founders and past pastors (group, name, role, years).</summary>
    public static readonly IReadOnlyList<(HistoryGroup Group, string Name, string Role, string Years)> HistoryPeople =
    [
        (HistoryGroup.Founder, "Rev. Lorem Ipsum", "Founding pastor", "1900–1931"),
        (HistoryGroup.Founder, "Deacon Dolor Sitamet", "Founding deacon", "from 1900"),
        (HistoryGroup.Founder, "Mother Consectetur", "Founding member", "from 1900"),
        (HistoryGroup.Pastor, "Rev. Adipiscing Elit", "Pastor", "1931–1968"),
        (HistoryGroup.Pastor, "Rev. Sed Tempor", "Pastor", "1968–2004"),
    ];

    public static readonly IReadOnlyList<string> GalleryCaptions =
    [
        "Lorem ipsum: Easter sunrise service",
        "Dolor sit amet: Vacation Bible School",
        "Consectetur: choir anniversary",
        "Adipiscing elit: fellowship dinner",
        "Sed do eiusmod: baptism Sunday",
        "Tempor incididunt: youth retreat",
        "Ut labore: community food drive",
        "Magna aliqua: church picnic",
    ];

    public static readonly IReadOnlyList<(MessageKind Kind, string Name, string? Message, int? Party, int DaysAgo)> Messages =
    [
        (MessageKind.PlanVisit, "Lorem Visitor", "We're new to the area. Is there a nursery during worship?", 4, 1),
        (MessageKind.Contact, "Ipsum Neighbor", "Lorem ipsum dolor sit amet: could someone call me about the food drive?", null, 2),
        (MessageKind.PlanVisit, "Dolor Family", null, 2, 5),
    ];

    public static readonly IReadOnlyList<(string? Subject, string Body, PrayerAudience Audience, bool Answered, int DaysAgo)> Prayers =
    [
        ("Healing", "Lorem ipsum dolor sit amet: please pray for my mother's recovery after surgery.", PrayerAudience.Church, false, 1),
        ("A new job", "Consectetur adipiscing elit: pray for wisdom as I look for work.", PrayerAudience.Church, false, 4),
        ("Thanksgiving", "Ut enim ad minim veniam: God answered our prayer for a safe trip!", PrayerAudience.Church, true, 9),
        ("Our family", "Duis aute irure dolor: please keep our family in prayer this month.", PrayerAudience.Church, false, 12),
        (null, "Excepteur sint occaecat: a private matter for the pastor only.", PrayerAudience.PastorOnly, false, 3),
    ];

    /// <summary>Order of service for the sample weekly programs ("Item: detail" per line).</summary>
    public const string OrderOfService =
        "Prelude: Organ\nCall to worship: Deacon Lorem\nHymn: Lorem Ipsum Hymn No. 1\nPrayer: Deacon Dolor\nScripture reading: Psalm 100\nAnnouncements: Church clerk\nTithes and offerings\nSelection: Choir\nSermon: Pastor\nInvitation to discipleship\nBenediction";

    public const string Announcements =
        "Lorem ipsum dolor sit amet: Bible study meets Wednesday at 7:00 PM.\n\nConsectetur adipiscing elit: the fellowship dinner is next Sunday after worship. Bring a dish to share.\n\nUt enim ad minim veniam: please keep our sick and shut-in in prayer.";

    public static readonly IReadOnlyList<(string Title, string Theme)> Sermons =
    [
        ("Lorem ipsum dolor", "Walking in faith"),
        ("Sit amet consectetur", "The good shepherd"),
        ("Adipiscing elit", "Grace for today"),
        ("Sed do eiusmod", "A heart of thanksgiving"),
        ("Tempor incididunt", "Light of the world"),
    ];

    /// <summary>Typical monthly amounts by finance line name; lines not listed get a small amount.</summary>
    public static readonly IReadOnlyDictionary<string, decimal> MonthlyAmounts = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
    {
        ["Tithes"] = 8200, ["Offerings"] = 1300, ["Building fund"] = 600, ["Other income"] = 150,
        ["Pastor"] = 3200, ["Secretary"] = 900, ["Musician"] = 600, ["Custodian"] = 400,
        ["Electric"] = 420, ["Water"] = 95, ["Gas"] = 160, ["Phone and internet"] = 120,
        ["Repairs"] = 300, ["Insurance"] = 350, ["Mortgage or rent"] = 1800,
        ["Missions"] = 500, ["Benevolence"] = 250, ["Youth"] = 200, ["Office and supplies"] = 180,
    };

    /// <summary>Invented givers with envelope numbers and street addresses for statements.</summary>
    public static readonly IReadOnlyList<(string Name, string Envelope, string Street, decimal Weekly)> Givers =
    [
        ("Ada and Ben Lorem", "101", "101 Sample Avenue", 120m),
        ("Clara Dolor", "102", "22 Example Street", 50m),
        ("David Sitamet", "103", "7 Placeholder Road", 75m),
        ("Esther Consectetur", "104", "15 Sample Avenue", 40m),
        ("Frank and Grace Adipiscing", "105", "300 Example Street", 150m),
        ("Henry Tempor", "106", "9 Lorem Lane", 25m),
        ("Irene Incididunt", "107", "48 Ipsum Court", 60m),
        ("James Labore", "108", "", 30m),
    ];

    public const string SampleCity = "Anytown";

    public static readonly IReadOnlyList<string> Accounts = ["Operating checking", "Building fund savings"];

    /// <summary>A made-up amount near the typical one, so months differ a little (same every time).</summary>
    public static decimal Amount(decimal typical, int monthIndex, string name)
    {
        var wobble = Math.Sin(monthIndex + name.Length) * 0.08;
        return Math.Round(typical * (decimal)(1 + wobble), 2);
    }

    /// <summary>A made-up attendance count for a service on a given week.</summary>
    public static int Attendance(int serviceIndex, int week)
    {
        var typical = serviceIndex switch { 0 => 45, 1 => 120, _ => 30 };
        return (int)Math.Round(typical * (1 + 0.1 * Math.Sin(week * 0.7 + serviceIndex)));
    }
}
