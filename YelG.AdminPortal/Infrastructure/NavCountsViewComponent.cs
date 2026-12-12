using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using YelG.BLL.Services.Evaluations;

namespace YelG.AdminPortal.Infrastructure
{
    /// <summary>
    /// The small counters of the menu: evaluations waiting for the signed-in user, and (for Admins) evaluations
    /// waiting for approval. Counted once per request; nothing is rendered for zero.
    /// </summary>
    public sealed class NavCountsViewComponent : ViewComponent
    {
        private const string CacheKey = "nav-counts";
        private readonly IEvaluationInsightsService _insights;

        public NavCountsViewComponent(IEvaluationInsightsService insights) => _insights = insights;

        public async Task<IViewComponentResult> InvokeAsync(bool approvals = false)
        {
            if (HttpContext.Items[CacheKey] is not ValueTuple<int, int> counts)
            {
                counts = await _insights.NavCountsAsync(HttpContext.RequestAborted);
                HttpContext.Items[CacheKey] = counts;
            }
            var (mine, awaiting) = counts;
            var count = approvals ? awaiting : mine;
            var title = approvals ? "بانتظار الاعتماد" : "بانتظار استيفائك";
            return new HtmlContentViewComponentResult(count == 0
                ? HtmlString.Empty
                : new HtmlString($"<span class=\"pill\" title=\"{title}\">{count}</span>"));
        }
    }
}
