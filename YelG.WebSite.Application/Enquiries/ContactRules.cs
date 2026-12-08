using System.Text.RegularExpressions;

namespace YelG.WebSite.Application.Enquiries
{
    /// <summary>
    /// What counts as a real email address and phone number on the public forms (consultation and job
    /// application). Stricter than "looks like an address": placeholder and throwaway addresses, mistyped mail
    /// domains and made-up numbers (0000…, 1234…) are refused, and an Egyptian mobile must be a real one.
    /// The page script (site.js: validEmail, validPhone) applies the same rules.
    /// </summary>
    public static partial class ContactRules
    {
        public static bool IsEmail(string email)
        {
            if (email.Length is 0 or > 256 || !EmailPattern().IsMatch(email)) return false;
            var at = email.LastIndexOf('@');
            var local = email[..at].ToLowerInvariant();
            var domain = email[(at + 1)..].ToLowerInvariant();
            if (local.StartsWith('.') || local.EndsWith('.') || local.Contains("..")) return false;
            if (local.Length > 2 && local.Distinct().Count() == 1) return false;   // aaaa@
            return !PlaceholderNames.Contains(local) && !RefusedDomains.Contains(domain);
        }

        public static bool IsPhone(string phone)
        {
            if (phone.Length > 40 || !PhonePattern().IsMatch(phone)) return false;
            var international = phone.StartsWith('+');
            var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
            if (!international && digits.StartsWith("00", StringComparison.Ordinal)) { international = true; digits = digits[2..]; }
            if (digits.Length is < 8 or > 15) return false;
            if (IsMadeUp(digits)) return false;

            if (international && digits.StartsWith("20", StringComparison.Ordinal))
            {
                // Egypt: +20 10 0667 7363 (also written +20 010…); a landline is the area code and 7 or 8 digits
                var national = digits[2..];
                if (national.StartsWith('0')) national = national[1..];
                return national.StartsWith('1') ? IsEgyptianMobile(national) : national.Length is >= 8 and <= 10;
            }
            // written the local way: 010 0667 7363
            if (!international && digits.StartsWith("01", StringComparison.Ordinal)) return IsEgyptianMobile(digits[1..]);
            return true;
        }

        /// <summary>Ten digits from the 1: 10, 11, 12 or 15 and eight more.</summary>
        private static bool IsEgyptianMobile(string national) => national.Length == 10 && "0125".Contains(national[1]);

        /// <summary>Seven of the same digit in a row, or nine digits counting up or down.</summary>
        private static bool IsMadeUp(string digits)
        {
            var run = 1;
            for (var i = 1; i < digits.Length; i++)
            {
                run = digits[i] == digits[i - 1] ? run + 1 : 1;
                if (run >= 7) return true;
            }
            for (var i = 0; i + 9 <= digits.Length; i++)
            {
                var window = digits.Substring(i, 9);
                if (Up.Contains(window, StringComparison.Ordinal) || Down.Contains(window, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private const string Up = "01234567890123456789";
        private const string Down = "98765432109876543210";

        private static readonly HashSet<string> PlaceholderNames = new(StringComparer.Ordinal)
        {
            "test", "testing", "tester", "asd", "asdf", "asdasd", "qwe", "qwerty", "abc", "abcd", "xyz", "xxx", "fake", "noemail", "nomail",
            "none", "null", "na", "example", "sample", "demo", "email", "mail", "name", "user", "anonymous", "123", "1234", "12345", "123456"
        };

        // placeholders, throwaway inboxes, and the usual slips of the big mail providers
        private static readonly HashSet<string> RefusedDomains = new(StringComparer.Ordinal)
        {
            "example.com", "example.org", "example.net", "test.com", "test.test", "email.com", "mail.com", "domain.com",
            "mailinator.com", "yopmail.com", "guerrillamail.com", "guerrillamail.net", "sharklasers.com", "10minutemail.com", "tempmail.com",
            "temp-mail.org", "tempmail.net", "trashmail.com", "getnada.com", "dispostable.com", "maildrop.cc", "fakeinbox.com",
            "throwawaymail.com", "mailnesia.com", "moakt.com", "emailondeck.com",
            "gmial.com", "gmai.com", "gamil.com", "gnail.com", "gmail.co", "gmail.con", "gmail.cm", "gmal.com", "gmaill.com",
            "hotmial.com", "hotmai.com", "hotmail.con", "hotmail.co", "yaho.com", "yahooo.com", "yahoo.con", "yahoo.co",
            "outlok.com", "outlook.con", "outlook.co", "icloud.con", "live.con"
        };

        // letters, digits and . _ % + - before the @; a domain of plain labels ending in letters
        [GeneratedRegex(@"^[A-Za-z0-9._%+\-]+@(?:[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?\.)+[A-Za-z]{2,}$")]
        private static partial Regex EmailPattern();

        [GeneratedRegex(@"^[+0-9][0-9\s()\-]{6,}$")]
        private static partial Regex PhonePattern();
    }
}
