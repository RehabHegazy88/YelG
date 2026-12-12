using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using YelG.BLL.Common;
using YelG.BLL.Services.Companies;
using YelG.BLL.ViewModel;

namespace YelG.AdminPortal.Infrastructure
{
    /// <summary>"CompanyFiles" settings: where the companies' documents are kept.</summary>
    public sealed class CompanyFilesOptions
    {
        /// <summary>A private folder (never served as static files). Relative paths are under the content root.</summary>
        public string Path { get; set; } = System.IO.Path.Combine("App_Data", "company-files");
    }

    /// <summary>Keeps the companies' documents in a folder on the server, each under a random name.</summary>
    public sealed class FolderCompanyFileStore : ICompanyFileStore
    {
        private readonly string _root;

        public FolderCompanyFileStore(CompanyFilesOptions options, IWebHostEnvironment environment)
        {
            _root = System.IO.Path.IsPathRooted(options.Path)
                ? options.Path
                : System.IO.Path.Combine(environment.ContentRootPath, options.Path);
        }

        public async Task<string> SaveAsync(Stream content, string extension, CancellationToken ct = default)
        {
            Directory.CreateDirectory(_root);
            var name = Guid.NewGuid().ToString("N") + extension;
            await using var file = new FileStream(System.IO.Path.Combine(_root, name), FileMode.CreateNew, FileAccess.Write);
            await content.CopyToAsync(file, ct);
            return name;
        }

        public Stream? OpenRead(string storedName)
        {
            var path = PathOf(storedName);
            return path is not null && File.Exists(path) ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read) : null;
        }

        public void Delete(string storedName)
        {
            var path = PathOf(storedName);
            if (path is not null && File.Exists(path)) File.Delete(path);
        }

        /// <summary>Only a plain file name inside the store; anything with a folder in it is refused.</summary>
        private string? PathOf(string storedName) =>
            storedName.Length > 0 && storedName == System.IO.Path.GetFileName(storedName)
                ? System.IO.Path.Combine(_root, storedName)
                : null;
    }

    /// <summary>
    /// "Smtp" settings. Host and FromAddress are required for sending; the password belongs in user-secrets
    /// or an environment variable (Smtp__Password), never in appsettings.json.
    /// </summary>
    public sealed class SmtpOptions
    {
        public string? Host { get; set; }
        public int Port { get; set; } = 587;
        public string? UserName { get; set; }
        public string? Password { get; set; }
        public string? FromAddress { get; set; }
        public string FromName { get; set; } = "YelG Advisory";

        /// <summary>STARTTLS (port 587) by default; false for implicit TLS (port 465).</summary>
        public bool UseStartTls { get; set; } = true;
    }

    public sealed class SmtpMinutesMailer : IMinutesMailer
    {
        private readonly SmtpOptions _options;
        private readonly ILogger<SmtpMinutesMailer> _logger;

        public SmtpMinutesMailer(SmtpOptions options, ILogger<SmtpMinutesMailer> logger)
        {
            _options = options;
            _logger = logger;
        }

        public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.Host) && !string.IsNullOrWhiteSpace(_options.FromAddress);

        public async Task SendAsync(MinutesEmail email, CancellationToken ct = default)
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
            foreach (var to in email.To) message.To.Add(MailboxAddress.Parse(to));
            message.Subject = email.Subject;
            message.Body = new BodyBuilder { HtmlBody = email.HtmlBody, TextBody = email.TextBody }.ToMessageBody();

            try
            {
                using var client = new SmtpClient { Timeout = 20000 };
                await client.ConnectAsync(_options.Host, _options.Port,
                    _options.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.SslOnConnect, ct);
                if (!string.IsNullOrEmpty(_options.UserName))
                    await client.AuthenticateAsync(_options.UserName, _options.Password ?? string.Empty, ct);
                await client.SendAsync(message, ct);
                await client.DisconnectAsync(true, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The user sees a plain message; the cause goes to the server log (never the password).
                _logger.LogError(ex, "Meeting minutes could not be sent through {Host}:{Port}", _options.Host, _options.Port);
                throw new BusinessRuleException("تعذّر إرسال المحضر بالبريد الآن. حاولي مرة أخرى، أو اطبعيه واحفظيه PDF.");
            }
        }
    }
}
