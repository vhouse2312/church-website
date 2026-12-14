using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Members.Pages.SickList;

public class IndexModel(SickListService sickList, IAuthorizationService authorization) : PageModel
{
    public IReadOnlyList<SickListCard> Sick { get; private set; } = [];

    public IReadOnlyList<SickListCard> ShutIn { get; private set; } = [];

    public bool CanManage { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var all = await sickList.ActiveAsync(cancellationToken);
        Sick = all.Where(c => c.Kind == SickListKind.Sick).ToList();
        ShutIn = all.Where(c => c.Kind == SickListKind.ShutIn).ToList();
        CanManage = (await authorization.ViewerAsync(User)).CanManageContent;
    }
}
