/* Dashboard sections. Each section ("In Services", "Site to Site Services") works on its own:
   - starts collapsed; the arrow in its heading shows / hides the cards
   - its own search box filters just its cards (typing also opens the section)
   - its own "Load more"
   Markup: section[data-section] > .dash-section-head [data-search] [data-count] [data-toggle]
                                 > [data-body] > [data-cards] .dashboard-card, [data-empty], [data-loadmore] */
(function () {
    'use strict';

    var PAGE_SIZE = 8;   // cards shown per section before "Load more"

    var sections = Array.prototype.slice.call(document.querySelectorAll('[data-section]')).map(function (el) {
        var cards = Array.prototype.slice.call(el.querySelectorAll('[data-cards] .dashboard-card'));
        return {
            el: el,
            cards: cards,
            search: el.querySelector('[data-search]'),
            count: el.querySelector('[data-count]'),
            toggle: el.querySelector('[data-toggle]'),
            body: el.querySelector('[data-body]'),
            empty: el.querySelector('[data-empty]'),
            more: el.querySelector('[data-loadmore]'),
            limit: PAGE_SIZE
        };
    });

    function setOpen(s, open) {
        if (!s.body) return;
        s.body.hidden = !open;
        if (s.toggle) {
            s.toggle.setAttribute('aria-expanded', open ? 'true' : 'false');
            s.toggle.classList.toggle('open', open);
        }
    }

    function render(s) {
        var term = s.search ? s.search.value.toLowerCase().trim() : '';

        var matches = s.cards.filter(function (c) {
            return (c.getAttribute('data-name') || '').indexOf(term) !== -1;
        });

        s.cards.forEach(function (c) { c.classList.add('dashboard-card-hidden'); });
        matches.slice(0, s.limit).forEach(function (c) { c.classList.remove('dashboard-card-hidden'); });

        // the badge is the number of services (or of matches while searching)
        if (s.count) s.count.textContent = matches.length;

        if (s.more) s.more.style.display = matches.length > s.limit ? '' : 'none';

        if (s.empty) {
            if (matches.length === 0) {
                s.empty.textContent = s.cards.length === 0 ? 'No services in this section yet.' : 'No services match your search.';
                s.empty.style.display = '';
            } else {
                s.empty.style.display = 'none';
            }
        }
    }

    sections.forEach(function (s) {
        if (s.toggle) {
            s.toggle.addEventListener('click', function () { setOpen(s, s.body.hidden); });
        }

        if (s.search) {
            s.search.addEventListener('input', function () {
                s.limit = PAGE_SIZE;
                if (s.search.value.trim()) setOpen(s, true);   // results are of no use hidden
                render(s);
            });
        }

        if (s.more) {
            s.more.addEventListener('click', function () { s.limit += PAGE_SIZE; render(s); });
        }

        setOpen(s, false);   // initially nothing is shown below the headings
        render(s);
    });
})();
