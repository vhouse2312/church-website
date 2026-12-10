using Church.Core.Entities;

namespace Church.Core.Content;

public sealed record Verse(string Reference, string Text);

/// <summary>
/// Built-in King James Version verses, used whenever leaders haven't scheduled one. Enough for a
/// year of weekly verses; with daily mode the list repeats every couple of months.
/// </summary>
public static class ScriptureRotation
{
    public static readonly IReadOnlyList<Verse> Verses =
    [
        new("John 3:16", "For God so loved the world, that he gave his only begotten Son, that whosoever believeth in him should not perish, but have everlasting life."),
        new("Psalm 23:1", "The LORD is my shepherd; I shall not want."),
        new("Proverbs 3:5-6", "Trust in the LORD with all thine heart; and lean not unto thine own understanding. In all thy ways acknowledge him, and he shall direct thy paths."),
        new("Philippians 4:13", "I can do all things through Christ which strengtheneth me."),
        new("Romans 8:28", "And we know that all things work together for good to them that love God, to them who are the called according to his purpose."),
        new("Isaiah 40:31", "But they that wait upon the LORD shall renew their strength; they shall mount up with wings as eagles; they shall run, and not be weary; and they shall walk, and not faint."),
        new("Jeremiah 29:11", "For I know the thoughts that I think toward you, saith the LORD, thoughts of peace, and not of evil, to give you an expected end."),
        new("Joshua 1:9", "Have not I commanded thee? Be strong and of a good courage; be not afraid, neither be thou dismayed: for the LORD thy God is with thee whithersoever thou goest."),
        new("Psalm 46:1", "God is our refuge and strength, a very present help in trouble."),
        new("Matthew 11:28", "Come unto me, all ye that labour and are heavy laden, and I will give you rest."),
        new("Psalm 118:24", "This is the day which the LORD hath made; we will rejoice and be glad in it."),
        new("Lamentations 3:22-23", "It is of the LORD's mercies that we are not consumed, because his compassions fail not. They are new every morning: great is thy faithfulness."),
        new("Psalm 119:105", "Thy word is a lamp unto my feet, and a light unto my path."),
        new("2 Timothy 1:7", "For God hath not given us the spirit of fear; but of power, and of love, and of a sound mind."),
        new("Hebrews 11:1", "Now faith is the substance of things hoped for, the evidence of things not seen."),
        new("Psalm 27:1", "The LORD is my light and my salvation; whom shall I fear? the LORD is the strength of my life; of whom shall I be afraid?"),
        new("Matthew 6:33", "But seek ye first the kingdom of God, and his righteousness; and all these things shall be added unto you."),
        new("Galatians 5:22-23", "But the fruit of the Spirit is love, joy, peace, longsuffering, gentleness, goodness, faith, Meekness, temperance: against such there is no law."),
        new("Ephesians 2:8-9", "For by grace are ye saved through faith; and that not of yourselves: it is the gift of God: Not of works, lest any man should boast."),
        new("1 John 1:9", "If we confess our sins, he is faithful and just to forgive us our sins, and to cleanse us from all unrighteousness."),
        new("Romans 6:23", "For the wages of sin is death; but the gift of God is eternal life through Jesus Christ our Lord."),
        new("John 14:6", "Jesus saith unto him, I am the way, the truth, and the life: no man cometh unto the Father, but by me."),
        new("Psalm 121:1-2", "I will lift up mine eyes unto the hills, from whence cometh my help. My help cometh from the LORD, which made heaven and earth."),
        new("Isaiah 41:10", "Fear thou not; for I am with thee: be not dismayed; for I am thy God: I will strengthen thee; yea, I will help thee; yea, I will uphold thee with the right hand of my righteousness."),
        new("Psalm 37:4", "Delight thyself also in the LORD; and he shall give thee the desires of thine heart."),
        new("Micah 6:8", "He hath shewed thee, O man, what is good; and what doth the LORD require of thee, but to do justly, and to love mercy, and to walk humbly with thy God?"),
        new("Proverbs 18:10", "The name of the LORD is a strong tower: the righteous runneth into it, and is safe."),
        new("Matthew 5:16", "Let your light so shine before men, that they may see your good works, and glorify your Father which is in heaven."),
        new("John 15:13", "Greater love hath no man than this, that a man lay down his life for his friends."),
        new("1 Corinthians 13:13", "And now abideth faith, hope, charity, these three; but the greatest of these is charity."),
        new("Psalm 34:8", "O taste and see that the LORD is good: blessed is the man that trusteth in him."),
        new("Nahum 1:7", "The LORD is good, a strong hold in the day of trouble; and he knoweth them that trust in him."),
        new("Psalm 100:4", "Enter into his gates with thanksgiving, and into his courts with praise: be thankful unto him, and bless his name."),
        new("James 1:5", "If any of you lack wisdom, let him ask of God, that giveth to all men liberally, and upbraideth not; and it shall be given him."),
        new("1 Peter 5:7", "Casting all your care upon him; for he careth for you."),
        new("Philippians 4:6-7", "Be careful for nothing; but in every thing by prayer and supplication with thanksgiving let your requests be made known unto God. And the peace of God, which passeth all understanding, shall keep your hearts and minds through Christ Jesus."),
        new("Psalm 91:1", "He that dwelleth in the secret place of the most High shall abide under the shadow of the Almighty."),
        new("Hebrews 13:8", "Jesus Christ the same yesterday, and to day, and for ever."),
        new("Romans 10:9", "That if thou shalt confess with thy mouth the Lord Jesus, and shalt believe in thine heart that God hath raised him from the dead, thou shalt be saved."),
        new("Psalm 133:1", "Behold, how good and how pleasant it is for brethren to dwell together in unity!"),
        new("Isaiah 26:3", "Thou wilt keep him in perfect peace, whose mind is stayed on thee: because he trusteth in thee."),
        new("Deuteronomy 31:6", "Be strong and of a good courage, fear not, nor be afraid of them: for the LORD thy God, he it is that doth go with thee; he will not fail thee, nor forsake thee."),
        new("Psalm 30:5", "For his anger endureth but a moment; in his favour is life: weeping may endure for a night, but joy cometh in the morning."),
        new("Matthew 28:20", "Teaching them to observe all things whatsoever I have commanded you: and, lo, I am with you alway, even unto the end of the world. Amen."),
        new("2 Corinthians 5:17", "Therefore if any man be in Christ, he is a new creature: old things are passed away; behold, all things are become new."),
        new("Psalm 55:22", "Cast thy burden upon the LORD, and he shall sustain thee: he shall never suffer the righteous to be moved."),
        new("Proverbs 16:3", "Commit thy works unto the LORD, and thy thoughts shall be established."),
        new("John 16:33", "These things I have spoken unto you, that in me ye might have peace. In the world ye shall have tribulation: but be of good cheer; I have overcome the world."),
        new("Psalm 19:14", "Let the words of my mouth, and the meditation of my heart, be acceptable in thy sight, O LORD, my strength, and my redeemer."),
        new("Romans 15:13", "Now the God of hope fill you with all joy and peace in believing, that ye may abound in hope, through the power of the Holy Ghost."),
        new("Numbers 6:24-26", "The LORD bless thee, and keep thee: The LORD make his face shine upon thee, and be gracious unto thee: The LORD lift up his countenance upon thee, and give thee peace."),
        new("Psalm 145:18", "The LORD is nigh unto all them that call upon him, to all that call upon him in truth."),
        new("Galatians 6:9", "And let us not be weary in well doing: for in due season we shall reap, if we faint not."),
        new("Psalm 150:6", "Let every thing that hath breath praise the LORD. Praise ye the LORD."),
    ];

    /// <summary>First day of the period containing <paramref name="today"/>: the day itself, or that week's Sunday.</summary>
    public static DateOnly PeriodStart(DateOnly today, ScriptureMode mode) =>
        mode == ScriptureMode.Weekly ? today.AddDays(-(int)today.DayOfWeek) : today;

    /// <summary>Length of a period in days.</summary>
    public static int PeriodDays(ScriptureMode mode) => mode == ScriptureMode.Weekly ? 7 : 1;

    /// <summary>The built-in verse for the period containing <paramref name="today"/>.</summary>
    public static Verse Pick(DateOnly today, ScriptureMode mode)
    {
        var start = PeriodStart(today, mode);
        var index = mode == ScriptureMode.Weekly ? start.DayNumber / 7 : start.DayNumber;
        return Verses[index % Verses.Count];
    }
}
