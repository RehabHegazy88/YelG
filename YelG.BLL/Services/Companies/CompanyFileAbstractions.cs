using YelG.BLL.ViewModel;

namespace YelG.BLL.Services.Companies
{
    /// <summary>
    /// The private store of the companies' documents (the web project keeps them in a folder that is never
    /// served as static files). Files are reached only through the company file's download action.
    /// </summary>
    public interface ICompanyFileStore
    {
        /// <summary>Keeps the content under a generated name and returns that name.</summary>
        Task<string> SaveAsync(Stream content, string extension, CancellationToken ct = default);

        /// <summary>The stored file, or null when it is missing.</summary>
        Stream? OpenRead(string storedName);

        void Delete(string storedName);
    }

    /// <summary>Sends meeting minutes by email (SMTP settings of the web project).</summary>
    public interface IMinutesMailer
    {
        /// <summary>False until the mail server is configured; the screens then explain instead of offering to send.</summary>
        bool IsConfigured { get; }

        Task SendAsync(MinutesEmail email, CancellationToken ct = default);
    }

    /// <summary>
    /// The document formats a company's file accepts, recognised by their first bytes (never by the name
    /// alone): PDF, Word, Excel, PowerPoint, and JPEG/PNG scans.
    /// </summary>
    public sealed record CompanyFileType(string ContentType, string Extension)
    {
        public const long MaxBytes = 20 * 1024 * 1024;

        public const string Accept = ".pdf,.doc,.docx,.xls,.xlsx,.ppt,.pptx,.jpg,.jpeg,.png";

        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        private static readonly byte[] Ole = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

        private static readonly Dictionary<string, string> ZipTypes = new()
        {
            [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation"
        };

        private static readonly Dictionary<string, string> OleTypes = new()
        {
            [".doc"] = "application/msword",
            [".xls"] = "application/vnd.ms-excel",
            [".ppt"] = "application/vnd.ms-powerpoint"
        };

        /// <param name="head">The first bytes of the file (at least 8).</param>
        /// <param name="fileName">Tells the Office formats apart: they share their first bytes.</param>
        public static CompanyFileType? Detect(ReadOnlySpan<byte> head, string fileName)
        {
            var ext = Path.GetExtension(fileName).ToLowerInvariant();
            if (head.Length >= 5 && head[..5].SequenceEqual("%PDF-"u8)) return new("application/pdf", ".pdf");
            if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return new("image/jpeg", ".jpg");
            if (head.Length >= 8 && head[..8].SequenceEqual(Png)) return new("image/png", ".png");
            if (head.Length >= 4 && head[0] == 0x50 && head[1] == 0x4B && head[2] == 0x03 && head[3] == 0x04
                && ZipTypes.TryGetValue(ext, out var zip)) return new(zip, ext);
            if (head.Length >= 8 && head[..8].SequenceEqual(Ole) && OleTypes.TryGetValue(ext, out var ole)) return new(ole, ext);
            return null;
        }
    }
}
