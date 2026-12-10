namespace Church.Web;

public static class RateLimits
{
    /// <summary>POSTs to register / login / password / contact forms: 10 per 5 minutes per IP address, per form.</summary>
    public const string Forms = "forms";
}
