(function () {
    document.addEventListener("DOMContentLoaded", function () {

        // ---- Phone Number: block any non-digit character as the user types ----
        var phoneInput = document.getElementById("PhoneNumber");
        if (phoneInput) {
            phoneInput.addEventListener("input", function () {
                var digitsOnly = phoneInput.value.replace(/[^0-9]/g, "");
                if (digitsOnly !== phoneInput.value) {
                    phoneInput.value = digitsOnly;
                }
            });
            // Also block the keystroke itself for browsers that fire keypress for non-digit keys
            phoneInput.addEventListener("keypress", function (e) {
                var char = String.fromCharCode(e.which || e.keyCode);
                if (!/[0-9]/.test(char)) {
                    e.preventDefault();
                }
            });
            // Digits typed via IME/paste land in "input"; strip non-digits from pasted text too
            phoneInput.addEventListener("paste", function (e) {
                var pasted = (e.clipboardData || window.clipboardData).getData("text");
                if (/[^0-9]/.test(pasted)) {
                    e.preventDefault();
                    var digitsOnly = pasted.replace(/[^0-9]/g, "");
                    var start = phoneInput.selectionStart;
                    var end = phoneInput.selectionEnd;
                    phoneInput.value = phoneInput.value.slice(0, start) + digitsOnly + phoneInput.value.slice(end);
                }
            });
        }

        // ---- Block special characters on all text fields except Email (and PhoneNumber, handled above) ----
        var formScope = document.getElementById("aqWaterForm") || document;
        var fields = formScope.querySelectorAll("input, textarea");
        var excludedTypes = ["email", "hidden", "submit", "button", "reset", "checkbox", "radio", "file", "date", "time", "datetime-local", "month", "week", "color", "range", "image"];

        fields.forEach(function (field) {
            var type = (field.type || "").toLowerCase();
            var isEmailField = type === "email" || /email/i.test(field.id) || /email/i.test(field.name);
            var isPhoneField = field.id === "PhoneNumber";

            if (isEmailField || isPhoneField || excludedTypes.indexOf(type) !== -1) {
                return;
            }

            // Allow letters, numbers, and spaces (plus newlines in textareas)
            var isTextarea = field.tagName.toLowerCase() === "textarea";
            var disallowedRegex = isTextarea ? /[^a-zA-Z0-9\s]/g : /[^a-zA-Z0-9 ]/g;
            var allowedCharRegex = isTextarea ? /[a-zA-Z0-9\s]/ : /[a-zA-Z0-9 ]/;

            field.addEventListener("input", function () {
                var cleaned = field.value.replace(disallowedRegex, "");
                if (cleaned !== field.value) {
                    field.value = cleaned;
                }
            });

            field.addEventListener("keypress", function (e) {
                if (e.ctrlKey || e.metaKey || e.altKey) {
                    return;
                }
                var char = String.fromCharCode(e.which || e.keyCode);
                if (!allowedCharRegex.test(char)) {
                    e.preventDefault();
                }
            });

            field.addEventListener("paste", function (e) {
                var pasted = (e.clipboardData || window.clipboardData).getData("text");
                if (disallowedRegex.test(pasted)) {
                    e.preventDefault();
                    var cleaned = pasted.replace(disallowedRegex, "");
                    var start = field.selectionStart;
                    var end = field.selectionEnd;
                    field.value = field.value.slice(0, start) + cleaned + field.value.slice(end);
                }
            });
        });

        // ---- Show the "please fill all mandatory fields" popup whenever the client-side
        // validator blocks a submit attempt on the water connection application form. ----
        if (typeof jQuery === "undefined") {
            return;
        }

        var $form = jQuery("#aqWaterForm");
        if ($form.length === 0) {
            return;
        }

        $form.on("invalid-form.validate", function () {
            var modalEl = document.getElementById("aqValidationModal");
            if (modalEl && window.bootstrap) {
                new bootstrap.Modal(modalEl).show();
            }
        });
    });
})();