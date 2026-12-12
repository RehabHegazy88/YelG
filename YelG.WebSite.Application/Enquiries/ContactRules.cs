using System.Text.RegularExpressions;

namespace YelG.WebSite.Application.Enquiries
{
    /// <summary>
    /// What counts as a real email address and phone number on the public forms (consultation and job
    /// application). Stricter than "looks like an address": placeholder and throwaway addresses, mistyped mail
    /// domains and made-up numbers (0000…, 1234…) are refused. A number may be from any country: with a + (or 00)
    /// it has to start with a real country code; without one it must be Egyptian, written the local way (0…), and a
    /// number starting 01 must be a real mobile.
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

            if (international)
            {
                var code = CountryCodeLength(digits);
                if (code == 0) return false;                                 // +00…, +999…: no such country
                if (digits[0] == '1') return digits.Length == 11;            // North America: ten digits after the 1
                if (digits.Length - code < 6) return false;
            }
            if (international && digits.StartsWith("20", StringComparison.Ordinal))
            {
                // Egypt: +20 10 0667 7363 (also written +20 010…); a landline is the area code and 7 or 8 digits
                var national = digits[2..];
                if (national.StartsWith('0')) national = national[1..];
                return national.StartsWith('1') ? IsEgyptianMobile(national) : national.Length is >= 8 and <= 10;
            }
            if (international) return true;
            // Without a country code the number has to be Egyptian, written the local way: a mobile (010 0667 7363) or the
            // area code and the number (02 2735 1234, 03 485 1234). Anything else (8054002077) needs its country code.
            if (digits[0] != '0') return false;
            if (digits.StartsWith("01", StringComparison.Ordinal)) return IsEgyptianMobile(digits[1..]);
            return digits.Length is 9 or 10;
        }

        /// <summary>How many leading digits are the country calling code (1 to 3), or 0 when there is no such code.</summary>
        private static int CountryCodeLength(string digits)
        {
            if (digits[0] is '1' or '7') return 1;
            if (TwoDigitCodes.Contains(" " + digits[..2] + " ", StringComparison.Ordinal)) return 2;
            var three = int.Parse(digits[..3]);
            foreach (var (from, to) in ThreeDigitCodes) if (three >= from && three <= to) return 3;
            return 0;
        }

        private const string TwoDigitCodes =
            " 20 27 30 31 32 33 34 36 39 40 41 43 44 45 46 47 48 49 51 52 53 54 55 56 57 58 60 61 62 63 64 65 66 81 82 84 86 90 91 92 93 94 95 98 ";

        private static readonly (int From, int To)[] ThreeDigitCodes =
        {
            (211, 213), (216, 216), (218, 218), (220, 258), (260, 269), (290, 291), (297, 299), (350, 359), (370, 378), (380, 383), (385, 387),
            (389, 389), (420, 421), (423, 423), (500, 509), (590, 599), (670, 670), (672, 683), (685, 692), (850, 850), (852, 853), (855, 856),
            (880, 880), (886, 886), (960, 968), (970, 977), (992, 996), (998, 998)
        };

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
