// Approval-document editor (CafDepartmentOfficer/ApprovalDocument).
// The letter is a list of blocks {kind, text, text2, align, indent}. Each block is drawn as editable
// "cells" on an A4-like sheet; Save posts the blocks back as JSON. Text keeps only <b> and <br>.
(function () {
    'use strict';

    var root = document.getElementById('aed');
    if (!root) return;

    var canEdit = root.dataset.canEdit === 'true';
    var saveUrl = root.dataset.saveUrl;
    var resetUrl = root.dataset.resetUrl;
    var pdfUrl = root.dataset.pdfUrl;
    var tokenInput = root.querySelector('input[name="__RequestVerificationToken"]');
    var token = tokenInput ? tokenInput.value : '';

    var paper = document.getElementById('aedPaper');
    var statusEl = document.getElementById('aedStatus');
    var blocks = [];
    try { blocks = JSON.parse(document.getElementById('aed-data').textContent) || []; } catch (e) { blocks = []; }
    // Accept either camelCase or PascalCase field names from the server.
    blocks = blocks.map(function (b) {
        return {
            kind: b.kind !== undefined ? b.kind : b.Kind,
            text: b.text !== undefined ? b.text : b.Text,
            text2: b.text2 !== undefined ? b.text2 : b.Text2,
            align: b.align !== undefined ? b.align : b.Align,
            indent: b.indent !== undefined ? b.indent : b.Indent,
            cells: b.cells !== undefined ? b.cells : b.Cells,
            widths: b.widths !== undefined ? b.widths : b.Widths,
            bordered: b.bordered !== undefined ? b.bordered : b.Bordered
        };
    });

    var focusedBlock = null;
    var dirty = false;
    var saving = false;

    // Enter inserts <br> instead of wrapping lines in <div> (Chrome/Edge/Firefox).
    try { document.execCommand('defaultParagraphSeparator', false, 'br'); } catch (e) { /* ignore */ }

    // ---------------------------------------------------------------- build the sheet

    function cell(html, extraClass, widthPt) {
        var c = document.createElement('div');
        c.className = 'aed-cell' + (extraClass ? ' ' + extraClass : '');
        if (widthPt > 0) { c.style.flex = '0 0 ' + widthPt + 'pt'; c.style.width = widthPt + 'pt'; }
        c.innerHTML = html || '';              // html was sanitised by the server (only <b>, <br> and entities)
        if (canEdit) c.setAttribute('contenteditable', 'true');
        c.setAttribute('spellcheck', 'true');
        return c;
    }

    function buildBlock(b) {
        var kind = ['split', 'label', 'cols', 'pagebreak'].indexOf(b.kind) >= 0 ? b.kind : 'p';
        var div = document.createElement('div');
        div.className = 'aed-block aed-kind-' + kind;
        div.dataset.kind = kind;
        div.dataset.align = (kind === 'p' || kind === 'cols') ? (b.align || 'left') : 'left';
        div.dataset.indent = kind === 'p' ? String(b.indent || 0) : '0';

        if (kind === 'pagebreak') {
            var marker = document.createElement('div');
            marker.className = 'aed-pagebreak';
            marker.textContent = 'Page break \u2014 the next part starts on a new page';
            div.appendChild(marker);
        } else if (kind === 'cols') {
            var cells = b.cells && b.cells.length ? b.cells : [''];
            var widths = b.widths || [];
            div._widths = cells.map(function (_, i) { return widths[i] > 0 ? widths[i] : 0; });
            div.dataset.bordered = b.bordered ? 'true' : 'false';
            cells.forEach(function (html, i) { div.appendChild(cell(html, 'aed-cell-col', div._widths[i])); });
        } else if (kind === 'p') {
            div.appendChild(cell(b.text));
        } else if (kind === 'split') {
            div.appendChild(cell(b.text, 'aed-cell-a'));
            div.appendChild(cell(b.text2, 'aed-cell-b'));
        } else {
            div.appendChild(cell(b.text, 'aed-cell-label'));
            div.appendChild(cell(b.text2, 'aed-cell-body'));
        }
        return div;
    }

    function render() {
        paper.innerHTML = '';
        blocks.forEach(function (b) { paper.appendChild(buildBlock(b)); });
    }

    // ---------------------------------------------------------------- DOM -> markup

    function esc(s) { return s.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;'); }

    function isBoldStyle(node) {
        var w = node.style && node.style.fontWeight;
        return w === 'bold' || w === 'bolder' || (parseInt(w, 10) >= 600);
    }

    function toMarkup(rootNode) {
        var out = '';
        (function walk(n) {
            for (var i = 0; i < n.childNodes.length; i++) {
                var c = n.childNodes[i];
                if (c.nodeType === 3) {
                    out += esc(c.nodeValue.replace(/\u00a0/g, ' '));
                } else if (c.nodeType === 1) {
                    var tag = c.tagName;
                    if (tag === 'BR') {
                        out += '<br>';
                    } else if (tag === 'DIV' || tag === 'P') {
                        if (out && !/<br>$/.test(out)) out += '<br>';
                        walk(c);
                    } else if (tag === 'B' || tag === 'STRONG' || isBoldStyle(c)) {
                        out += '<b>'; walk(c); out += '</b>';
                    } else {
                        walk(c);
                    }
                }
            }
        })(rootNode);
        return out.replace(/(<br>)+$/, '');        // browsers leave a trailing <br> in an emptied cell
    }

    function serialize() {
        var result = [];
        paper.querySelectorAll('.aed-block').forEach(function (div) {
            var cells = div.querySelectorAll('.aed-cell');
            var kind = div.dataset.kind;
            if (kind === 'pagebreak') { result.push({ kind: 'pagebreak' }); return; }
            if (kind === 'cols') {
                result.push({
                    kind: 'cols',
                    text: '',
                    cells: Array.prototype.map.call(cells, toMarkup),
                    widths: div._widths || [],
                    bordered: div.dataset.bordered === 'true',
                    align: div.dataset.align
                });
                return;
            }
            result.push({
                kind: kind,
                text: toMarkup(cells[0]),
                text2: cells.length > 1 ? toMarkup(cells[1]) : null,
                align: kind === 'p' ? div.dataset.align : 'left',
                indent: kind === 'p' ? parseInt(div.dataset.indent, 10) || 0 : 0
            });
        });
        return result;
    }

    // ---------------------------------------------------------------- toolbar

    function setStatus(text, isError) {
        if (!statusEl) return;
        statusEl.textContent = text;
        statusEl.classList.toggle('aed-status-error', !!isError);
        statusEl.classList.toggle('aed-status-dirty', !isError && dirty);
    }

    function markDirty() {
        if (!canEdit) return;
        dirty = true;
        setStatus('Unsaved changes');
    }

    function say(title, text, icon) {
        if (window.Swal) { Swal.fire({ title: title, text: text, icon: icon || 'info' }); }
        else { alert(title + (text ? '\n' + text : '')); }
    }

    function confirmAsk(title, text, confirmText, cb) {
        if (window.Swal) {
            Swal.fire({ title: title, text: text, icon: 'warning', showCancelButton: true, confirmButtonText: confirmText })
                .then(function (r) { if (r.isConfirmed) cb(); });
        } else if (confirm(title + '\n' + text)) { cb(); }
    }

    function applyAlign(value) {
        if (!focusedBlock || (focusedBlock.dataset.kind !== 'p' && focusedBlock.dataset.kind !== 'cols')) return;
        focusedBlock.dataset.align = value;
        markDirty();
    }

    function applyIndent(delta) {
        if (!focusedBlock || focusedBlock.dataset.kind !== 'p') return;
        var v = Math.max(0, Math.min(3, (parseInt(focusedBlock.dataset.indent, 10) || 0) + delta));
        focusedBlock.dataset.indent = String(v);
        markDirty();
    }

    function addParagraph() {
        var b = buildBlock({ kind: 'p', text: '', align: 'left', indent: 0 });
        if (focusedBlock && focusedBlock.parentNode === paper) paper.insertBefore(b, focusedBlock.nextSibling);
        else paper.appendChild(b);
        b.querySelector('.aed-cell').focus();
        markDirty();
    }

    function moveBlock(dir) {
        if (!focusedBlock) return;
        var cellToFocus = document.activeElement;
        if (dir < 0 && focusedBlock.previousElementSibling) paper.insertBefore(focusedBlock, focusedBlock.previousElementSibling);
        else if (dir > 0 && focusedBlock.nextElementSibling) paper.insertBefore(focusedBlock.nextElementSibling, focusedBlock);
        else return;
        if (cellToFocus && cellToFocus.focus) cellToFocus.focus();
        markDirty();
    }

    function deleteBlock() {
        if (!focusedBlock) return;
        if (paper.querySelectorAll('.aed-block').length <= 1) { say('Cannot delete', 'The document needs at least one paragraph.', 'warning'); return; }
        var target = focusedBlock;
        confirmAsk('Delete this paragraph?', 'It is removed from the document when you save.', 'Delete', function () {
            var next = target.nextElementSibling || target.previousElementSibling;
            paper.removeChild(target);
            focusedBlock = null;
            if (next) next.classList.add('aed-block-active');
            markDirty();
        });
    }

    function runCommand(cmd) {
        if (cmd === 'bold') { document.execCommand('bold'); markDirty(); }
        else if (cmd === 'align-left') applyAlign('left');
        else if (cmd === 'align-center') applyAlign('center');
        else if (cmd === 'align-right') applyAlign('right');
        else if (cmd === 'align-justify') applyAlign('justify');
        else if (cmd === 'indent') applyIndent(1);
        else if (cmd === 'outdent') applyIndent(-1);
        else if (cmd === 'add') addParagraph();
        else if (cmd === 'up') moveBlock(-1);
        else if (cmd === 'down') moveBlock(1);
        else if (cmd === 'delete') deleteBlock();
    }

    // ---------------------------------------------------------------- save / preview / reset

    function postJson(url, body) {
        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token },
            body: JSON.stringify(body || {})
        }).then(function (r) {
            return r.json().then(function (j) { return { ok: r.ok, data: j }; });
        });
    }

    function save() {
        if (!canEdit || saving) return Promise.resolve(false);
        saving = true;
        setStatus('Saving…');
        return postJson(saveUrl, { blocks: serialize() }).then(function (res) {
            saving = false;
            if (!res.ok) { setStatus('Not saved', true); say('Could not save', (res.data && res.data.error) || 'Please try again.', 'error'); return false; }
            dirty = false;
            setStatus('Saved ' + (res.data.savedAt || ''));
            return true;
        }).catch(function () {
            saving = false;
            setStatus('Not saved', true);
            say('Could not save', 'The server did not accept the document. Please sign in again and retry.', 'error');
            return false;
        });
    }

    function showPreview() {
        var frame = document.getElementById('aedPreviewFrame');
        frame.src = pdfUrl + (pdfUrl.indexOf('?') >= 0 ? '&' : '?') + 't=' + Date.now();
        document.getElementById('aedPreviewModal').style.display = 'flex';
    }

    function closePreview() {
        document.getElementById('aedPreviewModal').style.display = 'none';
        document.getElementById('aedPreviewFrame').src = 'about:blank';
    }

    function resetDocument() {
        confirmAsk('Discard your edits?', 'The document goes back to the version generated from the applicant\'s CAF.', 'Discard', function () {
            postJson(resetUrl, {}).then(function (res) {
                if (res.ok) { dirty = false; window.location.reload(); }
                else say('Could not reset', (res.data && res.data.error) || 'Please try again.', 'error');
            }).catch(function () { say('Could not reset', 'Please try again.', 'error'); });
        });
    }

    // ---------------------------------------------------------------- wiring

    render();

    paper.addEventListener('focusin', function (e) {
        var b = e.target.closest ? e.target.closest('.aed-block') : null;
        if (!b) return;
        if (focusedBlock) focusedBlock.classList.remove('aed-block-active');
        focusedBlock = b;
        b.classList.add('aed-block-active');
    });

    paper.addEventListener('click', function (e) {
        var b = e.target.closest ? e.target.closest('.aed-block') : null;
        if (!b) return;
        if (focusedBlock) focusedBlock.classList.remove('aed-block-active');
        focusedBlock = b;
        b.classList.add('aed-block-active');
    });

    var previewBtn = document.getElementById('aedPreviewPdf');
    if (previewBtn) previewBtn.addEventListener('click', function () {
        if (!canEdit) { showPreview(); return; }
        save().then(function (ok) { if (ok) showPreview(); });
    });
    var closeBtn = document.getElementById('aedPreviewClose');
    if (closeBtn) closeBtn.addEventListener('click', closePreview);

    if (canEdit) {
        paper.addEventListener('input', markDirty);

        // Paste as plain text so Word/web formatting never leaks into the letter.
        paper.addEventListener('paste', function (e) {
            e.preventDefault();
            var text = (e.clipboardData || window.clipboardData).getData('text/plain');
            document.execCommand('insertText', false, text);
        });

        var toolbar = document.getElementById('aedToolbar');
        // mousedown + preventDefault keeps the text selection (and focused paragraph) while a tool is used.
        toolbar.addEventListener('mousedown', function (e) {
            var btn = e.target.closest ? e.target.closest('.aed-tool') : null;
            if (btn) e.preventDefault();
        });
        toolbar.addEventListener('click', function (e) {
            var btn = e.target.closest ? e.target.closest('.aed-tool') : null;
            if (btn) runCommand(btn.dataset.cmd);
        });

        document.getElementById('aedSave').addEventListener('click', save);
        var resetBtn = document.getElementById('aedReset');
        if (resetBtn) resetBtn.addEventListener('click', resetDocument);

        document.addEventListener('keydown', function (e) {
            if ((e.ctrlKey || e.metaKey) && (e.key === 's' || e.key === 'S')) { e.preventDefault(); save(); }
        });

        window.addEventListener('beforeunload', function (e) {
            if (dirty) { e.preventDefault(); e.returnValue = ''; }
        });
    }
})();
