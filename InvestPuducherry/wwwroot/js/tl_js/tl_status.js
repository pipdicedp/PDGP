// Lightweight client-side search + "show N entries" for the status table
// (no external DataTables dependency — plain JS filter over the rendered rows).
(function () {
    var table = document.getElementById("statusTable");
    if (!table) return;

    var searchBox = document.getElementById("statusSearchBox");
    var pageSize = document.getElementById("statusPageSize");
    var rows = Array.prototype.slice.call(table.querySelectorAll("tbody tr"));

    function applyFilters() {
        var term = (searchBox.value || "").toLowerCase();
        var limit = parseInt(pageSize.value, 10);
        var shown = 0;

        rows.forEach(function (row) {
            var matches = row.textContent.toLowerCase().indexOf(term) !== -1;
            var withinLimit = shown < limit;

            if (matches && withinLimit) {
                row.style.display = "";
                shown++;
            } else {
                row.style.display = "none";
            }
        });
    }

    searchBox.addEventListener("input", applyFilters);
    pageSize.addEventListener("change", applyFilters);
    applyFilters();
})();

// Site to Site only: the ↻ icon in the Current Status cell asks the department for the latest status.
// Does nothing on the other status pages (they have no data-refresh-url on the table).
(function () {
    var table = document.getElementById("statusTable");
    if (!table) return;

    var url = table.getAttribute("data-refresh-url");
    if (!url) return;                       // not the Site to Site page

    var msg = document.getElementById("s2s-msg");

    // one listener on the table: works for every row, even rows the search box hid and showed again
    table.addEventListener("click", async function (e) {
        var btn = e.target.closest(".s2s-refresh");
        if (!btn || btn.disabled) return;

        var tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
        var oldText = btn.textContent;
        btn.disabled = true;
        btn.textContent = "…";
        if (msg) msg.textContent = "Checking with the department…";

        try {
            var fd = new FormData();
            fd.append("appCode", btn.getAttribute("data-app"));
            fd.append("__RequestVerificationToken", tokenInput ? tokenInput.value : "");

            var r = await fetch(url, { method: "POST", body: fd });
            var j = await r.json().catch(function () { return null; });

            if (!j) {
                if (msg) msg.textContent = "Could not check the status right now. Please try again.";
            } else if (j.success && j.changed) {
                location.reload();          // new status: show it with the history
                return;
            } else if (msg) {
                msg.textContent = j.message;   // "Already up to date." / "Please try again in a couple of minutes." / ...
            }
        } catch (err) {
            if (msg) msg.textContent = "Could not reach the server. Please try again.";
        } finally {
            btn.disabled = false;
            btn.textContent = oldText;
        }
    });
})();
