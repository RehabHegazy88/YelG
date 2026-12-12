using System.Net;
using System.Text;
using YelG.BLL.Common;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;

namespace YelG.BLL.Services.Companies
{
    /// <summary>
    /// Writes a meeting's minutes as an email: an Arabic (right-to-left) HTML body with inline styles, as
    /// mail programs need, and a plain-text copy. Everything a user typed is HTML-encoded.
    /// </summary>
    public static class MinutesEmailBuilder
    {
        public static MinutesEmail Build(MeetingMinutes minutes, IReadOnlyList<string> to)
        {
            var m = minutes.Meeting;
            var subject = $"محضر اجتماع رقم {m.Number} — {minutes.CompanyName} — {Labels.Day(m.HeldAt)}";

            var html = new StringBuilder()
                .Append("<div dir=\"rtl\" lang=\"ar\" style=\"font-family:Tahoma,Arial,sans-serif;font-size:14px;line-height:1.8;color:#1F2A44;max-width:680px\">")
                .Append("<h2 style=\"margin:0 0 4px;font-size:20px;color:#0A3177\">محضر اجتماع رقم ").Append(m.Number).Append("</h2>")
                .Append("<p style=\"margin:0 0 16px;color:#5A6690\">").Append(E(minutes.CompanyName)).Append("</p>")
                .Append("<table style=\"border-collapse:collapse;width:100%;margin-bottom:16px\">");
            Row(html, "الموضوع", m.Subject);
            Row(html, "التاريخ والوقت", Labels.Date(m.HeldAt));
            if (m.Place.Length > 0) Row(html, "المكان", m.Place);
            html.Append("</table>");

            foreach (var side in new[] { MeetingSide.Company, MeetingSide.Yelg })
            {
                var people = m.Attendees.Where(a => a.Side == side).ToList();
                if (people.Count == 0) continue;
                html.Append("<h3 style=\"margin:16px 0 4px;font-size:15px;color:#0A3177\">الحضور من ")
                    .Append(side == MeetingSide.Company ? E(minutes.CompanyName) : "YelG Advisory").Append("</h3><ul style=\"margin:0;padding-inline-start:20px\">");
                foreach (var a in people)
                    html.Append("<li>").Append(E(a.Name)).Append(a.Title.Length > 0 ? " — " + E(a.Title) : "").Append("</li>");
                html.Append("</ul>");
            }

            Section(html, "ملخص الاجتماع", m.Summary);
            if (m.Decisions.Length > 0) Section(html, "القرارات والخطوات التالية", m.Decisions);
            html.Append("<p style=\"margin-top:24px;color:#5A6690;font-size:12px\">أُرسل هذا المحضر من نظام YelG Lens. إذا كانت لديك ملاحظات عليه، يُرجى الرد على هذه الرسالة.</p></div>");

            var text = new StringBuilder()
                .AppendLine($"محضر اجتماع رقم {m.Number} — {minutes.CompanyName}")
                .AppendLine($"الموضوع: {m.Subject}")
                .AppendLine($"التاريخ والوقت: {Labels.Date(m.HeldAt)}");
            if (m.Place.Length > 0) text.AppendLine($"المكان: {m.Place}");
            foreach (var side in new[] { MeetingSide.Company, MeetingSide.Yelg })
            {
                var people = m.Attendees.Where(a => a.Side == side).ToList();
                if (people.Count == 0) continue;
                text.AppendLine().AppendLine(side == MeetingSide.Company ? $"الحضور من {minutes.CompanyName}:" : "الحضور من YelG Advisory:");
                foreach (var a in people) text.AppendLine("- " + a.Name + (a.Title.Length > 0 ? " — " + a.Title : ""));
            }
            text.AppendLine().AppendLine("ملخص الاجتماع:").AppendLine(m.Summary);
            if (m.Decisions.Length > 0) text.AppendLine().AppendLine("القرارات والخطوات التالية:").AppendLine(m.Decisions);

            return new MinutesEmail(to, subject, html.ToString(), text.ToString());
        }

        private static void Row(StringBuilder html, string label, string value) =>
            html.Append("<tr><td style=\"padding:6px 10px;border:1px solid #D3DCF0;background:#F4F7FD;width:150px;font-weight:bold\">").Append(label)
                .Append("</td><td style=\"padding:6px 10px;border:1px solid #D3DCF0\">").Append(E(value)).Append("</td></tr>");

        private static void Section(StringBuilder html, string title, string body) =>
            html.Append("<h3 style=\"margin:16px 0 4px;font-size:15px;color:#0A3177\">").Append(title).Append("</h3><p style=\"margin:0\">")
                .Append(E(body).Replace("\r\n", "\n").Replace("\n", "<br>")).Append("</p>");

        private static string E(string value) => WebUtility.HtmlEncode(value);
    }
}
