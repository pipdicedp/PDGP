using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using InvestPuducherry.Models.Caf;

namespace InvestPuducherry.Helpers
{
    /// <summary>
    /// Server-side checks for the Common Application Form. This is the authority: wwwroot/js/caf_js/caf.js
    /// repeats the same rules in the browser only to save the applicant a round trip.
    ///
    /// Every field is MANDATORY (empty = "... is required."). Beyond that, no field may contain special
    /// characters: Effective() gives each field its rule — an explicit CafField.Validation if one is set,
    /// otherwise by type (free text = letters/digits/spaces, Number = digits, Decimal = number with up to 2
    /// decimals). Only Udyam (hyphens) and Email (@ and .) need symbols, and they keep their own formats.
    /// </summary>
    public static class CafFieldValidator
    {
        private static readonly Regex AadhaarRx = new(@"^[2-9][0-9]{11}$", RegexOptions.Compiled);
        private static readonly Regex UdyamRx = new(@"^UDYAM-[A-Z]{2}-[0-9]{2}-[0-9]{7}$", RegexOptions.Compiled);
        private static readonly Regex PincodeRx = new(@"^[1-9][0-9]{5}$", RegexOptions.Compiled);
        private static readonly Regex Digits10Rx = new(@"^[0-9]{10}$", RegexOptions.Compiled);
        // The database (caf_basic_details CHECK constraints) only accepts mobile numbers that start with 6-9 and
        // e-mail addresses of the shape x@y.z; anything else is error 547 on save, so reject it here first.
        private static readonly Regex MobileRx = new(@"^[6-9][0-9]{9}$", RegexOptions.Compiled);
        private static readonly Regex EmailRx = new(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", RegexOptions.Compiled);
        private static readonly Regex LandlineRx = new(@"^[1-9][0-9]{9}$", RegexOptions.Compiled);
        // 4th letter = holder type: P person, C company, H HUF, A AOP, B BOI, G govt, J juridical person, L local authority, F firm/LLP, T trust
        private static readonly Regex PanRx = new(@"^[A-Z]{3}[PCHABGJLFT][A-Z][0-9]{4}[A-Z]$", RegexOptions.Compiled);
        private static readonly Regex FaxRx = new(@"^[0-9]{8,15}$", RegexOptions.Compiled);
        // \p{L} = any letter, \p{M} = vowel signs / marks (so Malayalam, Tamil, Hindi text works), \p{N} = digits
        private static readonly Regex LettersRx = new(@"^[\p{L}\p{M}]+( [\p{L}\p{M}]+)*$", RegexOptions.Compiled);
        private static readonly Regex AlphaNumRx = new(@"^[\p{L}\p{M}\p{N}]+( [\p{L}\p{M}\p{N}]+)*$", RegexOptions.Compiled);
        private static readonly Regex DigitsRx = new(@"^[0-9]+$", RegexOptions.Compiled);
        private static readonly Regex DecimalRx = new(@"^[0-9]+(\.[0-9]{1,2})?$", RegexOptions.Compiled);

        /// <summary>The rule that applies to a field: its explicit rule, else the default for its type.</summary>
        public static CafValidation Effective(CafField f)
        {
            if (f.Validation != CafValidation.None) return f.Validation;
            return f.Type switch
            {
                CafFieldType.Text or CafFieldType.TextArea => CafValidation.AlphaName,
                CafFieldType.Number => CafValidation.Digits,
                CafFieldType.Decimal => CafValidation.Decimal,
                CafFieldType.Email => CafValidation.Email,
                _ => CafValidation.None            // Select, Yes/No, Date: no free typing
            };
        }

        /// <summary>Longest value accepted for a field (also used as the input's maxlength).</summary>
        public static int? MaxLen(CafField f, CafValidation rule) => f.MaxLength ?? rule switch
        {
            CafValidation.Digits => 9,    // safe for int columns
            CafValidation.Decimal => 15,   // 12 integer digits + point + 2 decimals
            _ => null
        };

        /// <summary>Short example shown as the input's placeholder.</summary>
        public static string Example(CafValidation rule) => rule switch
        {
            CafValidation.Aadhaar => "12-digit Aadhar number",
            CafValidation.Udyam => "UDYAM-PY-00-0000000",
            CafValidation.Pincode => "6-digit pincode",
            CafValidation.Mobile10 => "10-digit mobile number",
            CafValidation.Email => "name@example.com",
            CafValidation.Phone10 => "10-digit phone number",
            CafValidation.Landline10 => "4132238764",
            CafValidation.Pan => "ABCPE1234F",
            CafValidation.Fax => "4132238764",
            _ => ""
        };

        /// <summary>Name used in the view's data-caf-rule attribute and looked up by caf.js.</summary>
        public static string RuleName(CafValidation rule) => rule switch
        {
            CafValidation.Aadhaar => "aadhaar",
            CafValidation.Udyam => "udyam",
            CafValidation.Pincode => "pincode",
            CafValidation.Mobile10 => "mobile10",
            CafValidation.Phone10 => "digits10",
            CafValidation.Email => "email",
            CafValidation.Landline10 => "landline10",
            CafValidation.Pan => "pan",
            CafValidation.Fax => "fax",
            CafValidation.LettersOnly => "letters",
            CafValidation.AlphaName => "name",
            CafValidation.Digits => "digits",
            CafValidation.Decimal => "decimal",
            _ => ""
        };

        /// <summary>"numeric" / "decimal" / "text" for the input's inputmode (mobile keyboards).</summary>
        public static string InputMode(CafValidation rule) => rule switch
        {
            CafValidation.Decimal => "decimal",
            CafValidation.Email => "email",
            CafValidation.Aadhaar or CafValidation.Pincode or CafValidation.Mobile10 or CafValidation.Phone10
                or CafValidation.Landline10 or CafValidation.Fax or CafValidation.Digits => "numeric",
            _ => "text"
        };

        /// <summary>
        /// Checks one value. Returns null when it is valid; otherwise the message to show (empty counts as invalid).
        /// "cleaned" is the value to store: trimmed, upper-cased where the format is upper-case, extra spaces collapsed.
        /// </summary>
        public static string? Validate(CafValidation rule, string label, string? raw, out string cleaned)
        {
            cleaned = (raw ?? string.Empty).Trim();
            if (cleaned.Length == 0) return $"{label} is required.";

            switch (rule)
            {
                case CafValidation.Aadhaar:
                    // Aadhaar is shown as 1234 5678 9012 on the card, so tolerate pasted spaces.
                    cleaned = cleaned.Replace(" ", "");
                    if (!cleaned.All(char.IsAsciiDigit))
                        return $"{label} must contain digits only (no letters or symbols).";
                    if (cleaned.Length != 12)
                        return $"{label} must be exactly 12 digits.";
                    if (!AadhaarRx.IsMatch(cleaned))
                        return $"{label} is not valid: it cannot start with 0 or 1.";
                    if (!VerhoeffIsValid(cleaned))
                        return $"{label} is not valid. Please check the number and re-enter it.";
                    return null;

                case CafValidation.Udyam:
                    cleaned = cleaned.ToUpperInvariant();
                    return UdyamRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must be in the format UDYAM-XX-00-0000000 (for example UDYAM-PY-00-1234567).";

                case CafValidation.Pincode:
                    if (!cleaned.All(char.IsAsciiDigit))
                        return $"{label} must contain digits only (no letters, spaces or symbols).";
                    if (cleaned.Length != 6)
                        return $"{label} must be exactly 6 digits.";
                    return PincodeRx.IsMatch(cleaned) ? null : $"{label} cannot start with 0.";

                case CafValidation.Mobile10:
                    if (!cleaned.All(char.IsAsciiDigit))
                        return $"{label} must contain digits only (no letters, spaces or symbols).";
                    if (cleaned.Length != 10)
                        return $"{label} must be exactly 10 digits.";
                    return MobileRx.IsMatch(cleaned) ? null : $"{label} must start with 6, 7, 8 or 9.";

                case CafValidation.Phone10:
                    if (!cleaned.All(char.IsAsciiDigit))
                        return $"{label} must contain digits only (no letters, spaces or symbols).";
                    return Digits10Rx.IsMatch(cleaned) ? null : $"{label} must be exactly 10 digits.";

                case CafValidation.Email:
                    return EmailRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must be a valid e-mail address such as name@example.com (no spaces).";

                case CafValidation.Landline10:
                    return LandlineRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must be 10 digits only: the STD code without the leading 0, then the 7-digit landline number (for example 4132238764).";

                case CafValidation.Pan:
                    cleaned = cleaned.ToUpperInvariant();
                    return PanRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must be in the format ABCPE1234F (5 letters, 4 digits, 1 letter; the 4th letter is P, C, H, A, B, G, J, L, F or T).";

                case CafValidation.Fax:
                    return FaxRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must contain digits only, 8 to 15 digits including the STD code without the leading 0 (for example 4132238764).";

                case CafValidation.LettersOnly:
                    cleaned = Regex.Replace(cleaned, @"\s+", " ");
                    return LettersRx.IsMatch(cleaned)
                        ? null
                        : $"{label} may contain only letters and spaces (no numbers or special characters).";

                case CafValidation.AlphaName:
                    cleaned = Regex.Replace(cleaned, @"\s+", " ");
                    return AlphaNumRx.IsMatch(cleaned)
                        ? null
                        : $"{label} may contain only letters, digits and spaces (no special characters).";

                case CafValidation.Digits:
                    return DigitsRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must contain digits only (no letters, spaces or symbols).";

                case CafValidation.Decimal:
                    return DecimalRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must be a number: digits with an optional decimal point and at most 2 decimal places (for example 12.5).";
            }

            return null;   // CafValidation.None (dropdowns, e-mail): filled is all that is checked
        }

        /// <summary>
        /// Validates a set of fields (a step's main fields, or one add-row form). Clean values are written back
        /// into <paramref name="posted"/>. Returns the errors keyed by field name — empty when everything is fine.
        /// </summary>
        public static Dictionary<string, string> ValidateFields(
            IEnumerable<CafField> fields, Dictionary<string, string?> posted, Func<CafField, string> labelOf)
        {
            var errors = new Dictionary<string, string>();

            foreach (var f in fields)
            {
                posted.TryGetValue(f.Name, out var raw);
                var rule = Effective(f);
                var label = labelOf(f);

                var error = Validate(rule, label, raw, out var cleaned);

                var max = MaxLen(f, rule);
                if (error == null && max.HasValue && cleaned.Length > max.Value)
                    error = $"{label} must not be longer than {max.Value} characters.";

                posted[f.Name] = cleaned;
                if (error != null) errors[f.Name] = error;
            }

            return errors;
        }

        /// <summary>Validates every main field of a step. Labels such as "State" repeat across sections, so those carry the section name.</summary>
        public static Dictionary<string, string> ValidateStep(CafStepDef step, Dictionary<string, string?> posted)
        {
            var counts = step.Fields.GroupBy(f => f.Label).ToDictionary(g => g.Key, g => g.Count());
            return ValidateFields(step.Fields, posted, f =>
                counts[f.Label] > 1 && !string.IsNullOrEmpty(f.Section) ? $"{f.Section}: {f.Label}" : f.Label);
        }

        // ---------------- Verhoeff checksum (the check digit Aadhaar uses) ----------------

        private static readonly int[,] D =
        {
            {0,1,2,3,4,5,6,7,8,9},
            {1,2,3,4,0,6,7,8,9,5},
            {2,3,4,0,1,7,8,9,5,6},
            {3,4,0,1,2,8,9,5,6,7},
            {4,0,1,2,3,9,5,6,7,8},
            {5,9,8,7,6,0,4,3,2,1},
            {6,5,9,8,7,1,0,4,3,2},
            {7,6,5,9,8,2,1,0,4,3},
            {8,7,6,5,9,3,2,1,0,4},
            {9,8,7,6,5,4,3,2,1,0}
        };

        private static readonly int[,] P =
        {
            {0,1,2,3,4,5,6,7,8,9},
            {1,5,7,6,2,8,3,0,9,4},
            {5,8,0,3,7,9,6,1,4,2},
            {8,9,1,6,0,4,3,5,2,7},
            {9,4,5,3,1,2,6,8,7,0},
            {4,2,8,6,5,7,3,9,0,1},
            {2,7,9,3,8,0,6,4,1,5},
            {7,0,4,6,9,1,3,2,5,8}
        };

        public static bool VerhoeffIsValid(string digits)
        {
            var c = 0;
            for (var i = 0; i < digits.Length; i++)
            {
                var digit = digits[digits.Length - 1 - i] - '0';
                c = D[c, P[i % 8, digit]];
            }
            return c == 0;
        }
    }
}
