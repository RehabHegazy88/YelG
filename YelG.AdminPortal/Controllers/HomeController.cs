using System.Diagnostics;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Services.Evaluations;
using YelG.Model.Enums;

namespace YelG.AdminPortal.Controllers;

public class HomeController : Controller
{
    private readonly IEvaluationService _evaluations;
    private readonly YelG.BLL.Services.Companies.ICompanyService _companies;

    public HomeController(IEvaluationService evaluations, YelG.BLL.Services.Companies.ICompanyService companies)
    {
        _evaluations = evaluations;
        _companies = companies;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var mine = await _evaluations.ListMineAsync(ct);
        var awaiting = User.IsAdmin()
            ? (await _evaluations.ListAllAsync(ct)).Where(e => e.Status == EvaluationStatus.Submitted).OrderBy(e => e.SubmittedAt).ToList()
            : new List<YelG.BLL.ViewModel.EvaluationListItem>();
        var companies = await _companies.SearchAsync(new YelG.BLL.ViewModel.CompanyFilter(null, null, null, null, 1), ct);

        return View(new HomeViewModel(mine, awaiting, companies.Counts));
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
