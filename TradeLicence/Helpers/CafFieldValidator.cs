using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using TradeLicence.Models.Caf;

namespace TradeLicence.Helpers
{
    /// <summary>
    /// Server-side format checks for the Common Application Form fields that carry a CafValidation
    /// rule. This is the authority: wwwroot/js/caf_js/caf.js repeats the same rules in the browser
    /// only to save the applicant a round trip, and cannot be trusted on its own.
    ///
    /// Every field of the data-entry steps is MANDATORY: an empty value is rejected with "... is required.",
    /// and a field that carries a format rule must also match it.
    /// </summary>
    public static class CafFieldValidator
    {
        private static readonly Regex AadhaarRx = new(@"^[2-9][0-9]{11}$", RegexOptions.Compiled);
        private static readonly Regex UdyamRx   = new(@"^UDYAM-[A-Z]{2}-[0-9]{2}-[0-9]{7}$", RegexOptions.Compiled);
        private static readonly Regex PincodeRx = new(@"^[1-9][0-9]{5}$", RegexOptions.Compiled);
        private static readonly Regex Digits10Rx = new(@"^[0-9]{10}$", RegexOptions.Compiled);
        // 4th letter = holder type: P person, C company, H HUF, A AOP, B BOI, G govt, J juridical person, L local authority, F firm/LLP, T trust
        private static readonly Regex PanRx     = new(@"^[A-Z]{3}[PCHABGJLFT][A-Z][0-9]{4}[A-Z]$", RegexOptions.Compiled);
        private static readonly Regex FaxCharsRx = new(@"^\+?[0-9][0-9 \-]*$", RegexOptions.Compiled);

        /// <summary>Short example shown as the input's placeholder.</summary>
        public static string Example(CafValidation rule) => rule switch
        {
            CafValidation.Aadhaar  => "12-digit Aadhar number",
            CafValidation.Udyam    => "UDYAM-PY-00-0000000",
            CafValidation.Pincode  => "6-digit pincode",
            CafValidation.Mobile10 => "10-digit mobile number",
            CafValidation.Phone10  => "10-digit phone number",
            CafValidation.Pan      => "ABCPE1234F",
            CafValidation.Fax      => "0413-2334455",
            _ => ""
        };

        /// <summary>Name used in the view's data-caf-rule attribute and looked up by caf.js.</summary>
        public static string RuleName(CafValidation rule) => rule switch
        {
            CafValidation.Aadhaar  => "aadhaar",
            CafValidation.Udyam    => "udyam",
            CafValidation.Pincode  => "pincode",
            CafValidation.Mobile10 => "digits10",
            CafValidation.Phone10  => "digits10",
            CafValidation.Pan      => "pan",
            CafValidation.Fax      => "fax",
            _ => ""
        };

        /// <summary>True when the field is typed as digits only (drives inputmode="numeric" in the view).</summary>
        public static bool IsDigitsOnly(CafValidation rule) =>
            rule is CafValidation.Aadhaar or CafValidation.Pincode or CafValidation.Mobile10 or CafValidation.Phone10;

        /// <summary>
        /// Checks one value. Returns null when it is valid; otherwise the message to show (empty counts as invalid).
        /// "cleaned" is the value to store: trimmed, upper-cased where the format is upper-case, and
        /// with stray spaces removed where they carry no meaning.
        /// </summary>
        public static string? Validate(CafValidation rule, string label, string? raw, out string cleaned)
        {
            cleaned = (raw ?? string.Empty).Trim();
            if (cleaned.Length == 0) return $"{label} is required.";
            if (rule == CafValidation.None) return null;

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
                    return PincodeRx.IsMatch(cleaned)
                        ? null
                        : $"{label} cannot start with 0.";

                case CafValidation.Mobile10:
                case CafValidation.Phone10:
                    if (!cleaned.All(char.IsAsciiDigit))
                        return $"{label} must contain digits only (no letters, spaces or symbols).";
                    return Digits10Rx.IsMatch(cleaned)
                        ? null
                        : $"{label} must be exactly 10 digits.";

                case CafValidation.Pan:
                    cleaned = cleaned.ToUpperInvariant();
                    return PanRx.IsMatch(cleaned)
                        ? null
                        : $"{label} must be in the format ABCPE1234F (5 letters, 4 digits, 1 letter; the 4th letter is P, C, H, A, B, G, J, L, F or T).";

                case CafValidation.Fax:
                    cleaned = Regex.Replace(cleaned, @"\s+", " ");
                    if (!FaxCharsRx.IsMatch(cleaned))
                        return $"{label} may contain only digits, spaces, hyphens and a leading +.";
                    var digitCount = cleaned.Count(char.IsAsciiDigit);
                    return digitCount is >= 8 and <= 15
                        ? null
                        : $"{label} must have 8 to 15 digits including the STD code (for example 0413-2334455).";
            }

            return null;
        }

        /// <summary>
        /// Validates every ruled field of a step. Clean values are written back into
        /// <paramref name="posted"/> (so they are what gets saved, and what is redisplayed on error).
        /// Returns the errors keyed by field name — empty when everything is fine.
        /// </summary>
        public static Dictionary<string, string> ValidateStep(CafStepDef step, Dictionary<string, string?> posted)
        {
            var errors = new Dictionary<string, string>();

            foreach (var f in step.Fields)
            {
                posted.TryGetValue(f.Name, out var raw);
                // Labels such as "State" or "Address Line 1" repeat across sections, so name the section too.
                var label = (f.Validation != CafValidation.None && f.Validation != CafValidation.Pincode) || string.IsNullOrEmpty(f.Section)
                    ? f.Label
                    : $"{f.Section}: {f.Label}";
                var error = Validate(f.Validation, label, raw, out var cleaned);
                posted[f.Name] = cleaned;
                if (error != null) errors[f.Name] = error;
            }

            return errors;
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
