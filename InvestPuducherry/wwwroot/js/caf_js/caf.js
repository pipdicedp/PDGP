/*
 * Common Application Form — "Add" button for each sub-table.
 *
 * Clicking "+ Add" on a sub-table immediately POSTs that row to the server
 * (dbo.caf_*_sub_table*) and, on success, appends it to the mini-table below
 * — it is NOT just held in the browser until a later bulk "Save". Clicking
 * "Delete" on a row removes it from the database the same way.
 *
 * The main step fields (Name of Industry, Land Cost, etc.) are an ordinary
 * <form method="post">, submitted normally by "Save & Next" — no JS needed
 * for those.
 */
(function () {
    'use strict';

    var tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : '';

    function confirmDelete(onConfirm) {
        if (window.Swal) {
            Swal.fire({
                icon: 'warning',
                title: 'Delete this row?',
                text: 'This cannot be undone.',
                showCancelButton: true,
                confirmButtonText: 'Yes, delete',
                cancelButtonText: 'Cancel',
                confirmButtonColor: '#B3261E'
            }).then(function (result) {
                if (result.isConfirmed) onConfirm();
            });
        } else if (window.confirm('Delete this row? This cannot be undone.')) {
            onConfirm();
        }
    }

    function showError(message) {
        if (window.Swal) {
            Swal.fire({ icon: 'error', title: 'Could not save', text: message, confirmButtonColor: '#1a3a52' });
        } else {
            alert(message);
        }
    }

    function post(url, params) {
        params.append('__RequestVerificationToken', token);
        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'X-Requested-With': 'XMLHttpRequest' },
            body: params
        }).then(function (res) {
            return res.json().catch(function () { return {}; }).then(function (data) {
                if (!res.ok) throw new Error(data.error || 'Request failed.');
                return data;
            });
        });
    }

    Array.prototype.forEach.call(document.querySelectorAll('.caf-subtable'), function (fieldset) {
        var step = fieldset.getAttribute('data-step');
        var subKey = fieldset.getAttribute('data-subkey');
        var inputs = fieldset.querySelectorAll('.caf-sub-input');
        var body = fieldset.querySelector('.caf-subtable-body');
        var emptyNote = fieldset.querySelector('.caf-subtable-empty');
        var addBtn = fieldset.querySelector('.caf-add-row');

        function currentValues() {
            var values = {};
            inputs.forEach(function (el) { values[el.getAttribute('data-field')] = el.value; });
            return values;
        }

        // Every field of a new row is mandatory and follows its format rule (same rules as the main form).
        function ruleOf(el) {
            var all = window.CafRules;
            return all ? all[el.getAttribute('data-caf-rule')] : null;
        }

        function labelOfInput(el) {
            var group = el.closest('.caf-subtable-field');
            var lab = group && group.querySelector('label');
            return lab ? lab.textContent.replace('*', '').replace(/\s+/g, ' ').trim() : 'This field';
        }

        function rowProblems() {
            var messages = [], first = null;
            inputs.forEach(function (el) {
                var rule = ruleOf(el), value = el.value.trim(), label = labelOfInput(el), message = '';
                if (value === '') message = label + ' is required.';
                else if (rule) message = rule.check(value, label);
                el.classList.toggle('is-invalid', !!message);
                if (message) { messages.push(message); if (!first) first = el; }
            });
            if (first) first.focus();
            return messages;
        }

        inputs.forEach(function (el) {
            el.addEventListener('input', function () {
                var rule = ruleOf(el);   // looked up now: the rules are defined further down this file
                if (rule) {
                    var cleaned = rule.clean(el.value, el.maxLength > 0 ? el.maxLength : 0);
                    if (cleaned !== el.value) el.value = cleaned;
                }
                el.classList.remove('is-invalid');
            });
            el.addEventListener('change', function () { el.classList.remove('is-invalid'); });
        });

        function appendRow(id, values) {
            var tr = document.createElement('tr');
            tr.setAttribute('data-id', id);

            inputs.forEach(function (el) {
                var td = document.createElement('td');
                td.textContent = values[el.getAttribute('data-field')] || '';
                tr.appendChild(td);
            });

            var actionTd = document.createElement('td');
            actionTd.className = 'caf-col-action';
            var delBtn = document.createElement('button');
            delBtn.type = 'button';
            delBtn.className = 'btn btn-danger btn-sm caf-delete-row';
            delBtn.textContent = 'Delete';
            actionTd.appendChild(delBtn);
            tr.appendChild(actionTd);

            body.appendChild(tr);
            if (emptyNote) emptyNote.style.display = 'none';
        }

        addBtn.addEventListener('click', function () {
            var problems = rowProblems();
            if (problems.length) {
                showError(problems.join(' '));
                return;
            }

            var values = currentValues();

            var params = new URLSearchParams();
            params.append('step', step);
            params.append('subKey', subKey);
            Object.keys(values).forEach(function (k) { params.append(k, values[k] || ''); });

            addBtn.disabled = true;
            post('/common_application_form/subrow/add', params)
                .then(function (data) {
                    appendRow(data.id, data.values || values);
                    inputs.forEach(function (el) { el.value = ''; });
                })
                .catch(function (err) { showError(err.message); })
                .finally(function () { addBtn.disabled = false; });
        });

        body.addEventListener('click', function (e) {
            var btn = e.target.closest('.caf-delete-row');
            if (!btn) return;

            var row = btn.closest('tr');
            var id = row.getAttribute('data-id');

            confirmDelete(function () {
                var params = new URLSearchParams();
                params.append('step', step);
                params.append('subKey', subKey);
                params.append('id', id);

                post('/common_application_form/subrow/delete', params)
                    .then(function () {
                        row.remove();
                        if (!body.querySelector('tr') && emptyNote) emptyNote.style.display = '';
                    })
                    .catch(function (err) { showError(err.message); });
            });
        });
    });

    // ------------------------------------------------------------------
    // Application Preview — "Submit Application" button.
    // (caf.js is also loaded on the data-entry steps, so everything is
    //  null-guarded: on those pages these elements simply don't exist.)
    // ------------------------------------------------------------------
    var previewPage = document.getElementById('cafPreviewPage');
    var submitForm = document.getElementById('cafSubmitForm');
    var submitBtn = document.getElementById('cafSubmitBtn');

    // After a successful submit the server redirects back to the preview with data-just-submitted="true".
    if (previewPage && previewPage.getAttribute('data-just-submitted') === 'true') {
        var statusUrl = previewPage.getAttribute('data-status-url');
        if (window.Swal) {
            Swal.fire({
                icon: 'success',
                title: 'Application submitted',
                text: 'Your application has been sent to the Industry Department.',
                confirmButtonText: 'Track Status',
                confirmButtonColor: '#1D6E3E',
                allowOutsideClick: false
            }).then(function () { window.location.href = statusUrl; });
        } else {
            alert('Application submitted.');
            window.location.href = statusUrl;
        }
    }

    if (submitForm && submitBtn) {
        var sendSubmit = function () {
            submitBtn.disabled = true; // no double submit
            submitForm.submit();
        };

        submitBtn.addEventListener('click', function () {
            if (submitBtn.disabled) return;

            if (window.Swal) {
                Swal.fire({
                    icon: 'question',
                    title: 'Submit this application?',
                    text: 'Once submitted it cannot be edited unless the Industry Department returns it.',
                    showCancelButton: true,
                    confirmButtonText: 'Yes, Submit',
                    cancelButtonText: 'Cancel',
                    confirmButtonColor: '#1D6E3E',
                    cancelButtonColor: '#6B7280',
                    reverseButtons: true
                }).then(function (result) {
                    if (result.isConfirmed) sendSubmit();
                });
            } else if (window.confirm('Submit this application? It cannot be edited afterwards.')) {
                sendSubmit();
            }
        });
    }

    /* ---------- Field format validation ----------
       Rules: Aadhar (12 digits + checksum), Udyam registration number, 10-digit mobile / phone,
       PAN and fax. Letters are blocked as the applicant types in the digit-only fields.
       The server (Helpers/CafFieldValidator.cs) enforces the same rules again — keep the two in step.
       Every one of these fields is mandatory: empty is an error, and a filled field must be valid. */
    (function () {
        var form = document.getElementById('cafStepForm');
        if (!form) return;
        form.setAttribute('novalidate', 'novalidate');   // our own messages replace the browser's one-at-a-time tooltips
        // Every ordinary input / select / textarea of the step (not the "Add row" mini-forms, not the file inputs).
        var fields = form.querySelectorAll('fieldset.tl-section:not(.caf-subtable):not(.caf-documents) .form-control');
        if (!fields.length) return;

        // Verhoeff checksum — the check digit at the end of every Aadhar number.
        var D = [[0, 1, 2, 3, 4, 5, 6, 7, 8, 9], [1, 2, 3, 4, 0, 6, 7, 8, 9, 5], [2, 3, 4, 0, 1, 7, 8, 9, 5, 6], [3, 4, 0, 1, 2, 8, 9, 5, 6, 7], [4, 0, 1, 2, 3, 9, 5, 6, 7, 8],
        [5, 9, 8, 7, 6, 0, 4, 3, 2, 1], [6, 5, 9, 8, 7, 1, 0, 4, 3, 2], [7, 6, 5, 9, 8, 2, 1, 0, 4, 3], [8, 7, 6, 5, 9, 3, 2, 1, 0, 4], [9, 8, 7, 6, 5, 4, 3, 2, 1, 0]];
        var P = [[0, 1, 2, 3, 4, 5, 6, 7, 8, 9], [1, 5, 7, 6, 2, 8, 3, 0, 9, 4], [5, 8, 0, 3, 7, 9, 6, 1, 4, 2], [8, 9, 1, 6, 0, 4, 3, 5, 2, 7],
        [9, 4, 5, 3, 1, 2, 6, 8, 7, 0], [4, 2, 8, 6, 5, 7, 3, 9, 0, 1], [2, 7, 9, 3, 8, 0, 6, 4, 1, 5], [7, 0, 4, 6, 9, 1, 3, 2, 5, 8]];
        function verhoeff(digits) {
            var c = 0, rev = digits.split('').reverse();
            for (var i = 0; i < rev.length; i++) c = D[c][P[i % 8][parseInt(rev[i], 10)]];
            return c === 0;
        }

        var RULES = {
            aadhaar: {
                clean: function (v) { return v.replace(/\D/g, '').slice(0, 12); },
                check: function (v, label) {
                    if (v.length !== 12) return label + ' must be exactly 12 digits.';
                    if (!/^[2-9]/.test(v)) return label + ' is not valid: it cannot start with 0 or 1.';
                    if (!verhoeff(v)) return label + ' is not valid. Please check the number and re-enter it.';
                    return '';
                }
            },
            udyam: {
                clean: function (v) { return v.toUpperCase().replace(/[^A-Z0-9-]/g, '').slice(0, 19); },
                check: function (v, label) {
                    return /^UDYAM-[A-Z]{2}-[0-9]{2}-[0-9]{7}$/.test(v)
                        ? '' : label + ' must be in the format UDYAM-XX-00-0000000 (for example UDYAM-PY-00-1234567).';
                }
            },
            pincode: {
                clean: function (v) { return v.replace(/\D/g, '').slice(0, 6); },
                check: function (v, label) {
                    if (v.length !== 6) return label + ' must be exactly 6 digits.';
                    return /^[1-9]/.test(v) ? '' : label + ' cannot start with 0.';
                }
            },
            digits10: {
                clean: function (v) { return v.replace(/\D/g, '').slice(0, 10); },
                check: function (v, label) {
                    return /^[0-9]{10}$/.test(v) ? '' : label + ' must be exactly 10 digits.';
                }
            },
            pan: {
                clean: function (v) { return v.toUpperCase().replace(/[^A-Z0-9]/g, '').slice(0, 10); },
                check: function (v, label) {
                    return /^[A-Z]{3}[PCHABGJLFT][A-Z][0-9]{4}[A-Z]$/.test(v)
                        ? '' : label + ' must be in the format ABCPE1234F (5 letters, 4 digits, 1 letter; the 4th letter is P, C, H, A, B, G, J, L, F or T).';
                }
            },
            mobile10: {
                clean: function (v) { return v.replace(/\D/g, '').slice(0, 10); },
                check: function (v, label) {
                    if (v.length !== 10) return label + ' must be exactly 10 digits.';
                    return /^[6-9]/.test(v) ? '' : label + ' must start with 6, 7, 8 or 9.';
                }
            },
            email: {
                clean: function (v, max) { return v.replace(/\s/g, '').slice(0, max || 150); },
                check: function (v, label) {
                    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(v)
                        ? '' : label + ' must be a valid e-mail address such as name@example.com (no spaces).';
                }
            },
            landline10: {
                clean: function (v) { return v.replace(/\D/g, '').slice(0, 10); },
                check: function (v, label) {
                    return /^[1-9][0-9]{9}$/.test(v)
                        ? '' : label + ' must be 10 digits only: the STD code without the leading 0, then the 7-digit landline number (for example 4132238764).';
                }
            },
            fax: {
                clean: function (v) { return v.replace(/\D/g, '').slice(0, 15); },
                check: function (v, label) {
                    return /^[0-9]{8,15}$/.test(v)
                        ? '' : label + ' must contain digits only, 8 to 15 digits including the STD code without the leading 0 (for example 4132238764).';
                }
            },
            letters: {
                clean: function (v) { return v.replace(/[^\p{L}\p{M} ]/gu, '').replace(/^ +/, '').replace(/ {2,}/g, ' '); },
                check: function (v, label) {
                    return /^[\p{L}\p{M}]+( [\p{L}\p{M}]+)*$/u.test(v)
                        ? '' : label + ' may contain only letters and spaces (no numbers or special characters).';
                }
            },
            name: {
                clean: function (v) { return v.replace(/[^\p{L}\p{M}\p{N} ]/gu, '').replace(/^ +/, '').replace(/ {2,}/g, ' '); },
                check: function (v, label) {
                    return /^[\p{L}\p{M}\p{N}]+( [\p{L}\p{M}\p{N}]+)*$/u.test(v)
                        ? '' : label + ' may contain only letters, digits and spaces (no special characters).';
                }
            },
            digits: {
                clean: function (v, max) { return v.replace(/\D/g, '').slice(0, max || 9); },
                check: function (v, label) {
                    return /^[0-9]+$/.test(v) ? '' : label + ' must contain digits only (no letters, spaces or symbols).';
                }
            },
            decimal: {
                // digits plus one decimal point, at most 2 decimal places
                clean: function (v, max) {
                    var t = v.replace(/[^0-9.]/g, ''), i = t.indexOf('.');
                    if (i >= 0) t = t.slice(0, i + 1) + t.slice(i + 1).replace(/\./g, '').slice(0, 2);
                    return t.slice(0, max || 15);
                },
                check: function (v, label) {
                    return /^[0-9]+(\.[0-9]{1,2})?$/.test(v)
                        ? '' : label + ' must be a number: digits with an optional decimal point and at most 2 decimal places (for example 12.5).';
                }
            }
        };

        window.CafRules = RULES;   // the add-row forms of the sub-tables reuse these rules

        function errBox(el) { return document.getElementById('caf_err_' + el.name); }

        function plainLabel(el) {
            var lab = form.querySelector('label[for="' + el.id + '"]');
            return lab ? lab.textContent.replace('*', '').replace(/\s+/g, ' ').trim() : 'This field';
        }

        // Labels such as "State" or "Pincode" repeat across sections, so those get "Section: Label".
        function labelOf(el) {
            var text = plainLabel(el), same = 0;
            Array.prototype.forEach.call(fields, function (o) { if (plainLabel(o) === text) same++; });
            if (same < 2) return text;
            var set = el.closest('fieldset');
            var legend = set && set.querySelector('legend');
            var section = legend ? legend.textContent.replace(/\s+/g, ' ').trim() : '';
            return section ? section + ': ' + text : text;
        }

        function show(el, message) {
            el.classList.toggle('is-invalid', !!message);
            var box = errBox(el);
            if (box) box.textContent = message || '';
        }

        // Returns the error message ('' when valid) and shows it under the field.
        function validate(el) {
            var rule = RULES[el.getAttribute('data-caf-rule')];   // undefined for fields that only need to be filled
            var value = el.value.trim();
            var label = labelOf(el);
            var message = value === '' ? label + ' is required.' : (rule ? rule.check(value, label) : '');
            show(el, message);
            return message;
        }

        Array.prototype.forEach.call(fields, function (el) {
            var rule = RULES[el.getAttribute('data-caf-rule')];
            var box = errBox(el);
            if (box && box.textContent.trim()) el.classList.add('is-invalid');   // error sent back by the server

            // Block characters that can never be valid, including pasted text.
            el.addEventListener('input', function () {
                if (rule) {
                    var cleaned = rule.clean(el.value, el.maxLength > 0 ? el.maxLength : 0);
                    if (cleaned !== el.value) el.value = cleaned;
                }
                if (el.classList.contains('is-invalid')) validate(el);   // clear the message as soon as it is fixed
            });

            el.addEventListener('change', function () { validate(el); });   // dropdowns

            el.addEventListener('blur', function () {
                if (el.tagName !== 'SELECT') el.value = el.value.trim();
                validate(el);
            });
        });

        function esc(text) {
            var d = document.createElement('div');
            d.textContent = text;
            return d.innerHTML;
        }

        form.addEventListener('submit', function (e) {
            var messages = [], first = null;

            Array.prototype.forEach.call(fields, function (el) {
                var message = validate(el);
                if (message) {
                    messages.push(message);
                    if (!first) first = el;
                }
            });

            if (!messages.length) return;

            e.preventDefault();
            if (first) first.focus();

            if (window.Swal) {
                Swal.fire({
                    icon: 'error',
                    title: 'Please correct the highlighted fields',
                    html: '<ul style="text-align:left;margin:0;padding-left:1.1em;">' +
                        messages.map(function (m) { return '<li>' + esc(m) + '</li>'; }).join('') + '</ul>',
                    confirmButtonColor: '#1a3a52'
                });
            } else {
                alert(messages.join('\n'));
            }
        });
    })();

    /* ---------- Step 6: quick client-side check of chosen documents ----------
   The server re-checks everything (size, extension, and the file's real
   type); this only saves the applicant a round trip. */
    (function () {
        var MAX_BYTES = 1 * 1024 * 1024;   // 1 MB — keep in step with CafFormMetadata.MaxDocumentBytes
        var OK_EXT = /\.(pdf|jpe?g|png)$/i;

        document.querySelectorAll('.caf-file-input').forEach(function (input) {
            input.addEventListener('change', function () {
                var file = input.files && input.files[0];
                if (!file) return;

                var problem = null;
                if (!OK_EXT.test(file.name)) problem = 'Only PDF, JPG or PNG files are accepted.';
                else if (file.size > MAX_BYTES) problem = 'This file is larger than 1 MB. Please choose a file of 1 MB or less.';

                if (problem) {
                    input.value = '';
                    if (window.Swal) Swal.fire({ icon: 'warning', title: 'Cannot use this file', text: problem });
                    else alert(problem);
                }
            });
        });

        var docForm = document.getElementById('cafStepForm');
        if (docForm) {
            docForm.addEventListener('submit', function (e) {
                var inputs = Array.prototype.slice.call(document.querySelectorAll('.caf-file-input'));
                var tooBig = inputs.filter(function (input) {
                    return input.files && input.files[0] && input.files[0].size > MAX_BYTES;
                });
                // Every document is mandatory: a slot needs a newly chosen file or one uploaded earlier.
                var missing = inputs.filter(function (input) {
                    var chosen = input.files && input.files[0];
                    var group = input.closest('.caf-doc');
                    var onFile = group && group.querySelector('.caf-doc-uploaded');
                    return !chosen && !onFile;
                }).map(function (input) {
                    var lab = document.querySelector('label[for="' + input.id + '"]');
                    return lab ? lab.textContent.replace('*', '').trim() : 'Document';
                });

                if (tooBig.length || missing.length) {
                    e.preventDefault();
                    var msg = missing.length
                        ? 'Please upload every document. Missing: ' + missing.join(', ') + '.'
                        : 'Each document must be 1 MB or smaller.';
                    if (window.Swal) Swal.fire({ icon: 'warning', title: missing.length ? 'Documents missing' : 'File too large', text: msg });
                    else alert(msg);
                }
            });
        }
    })();

})();
