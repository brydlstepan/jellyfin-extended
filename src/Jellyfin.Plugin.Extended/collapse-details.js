// On an item's page, hides the credits and tags behind a Show more button. The styles that come with it do the hiding.
(function () {
    'use strict';

    // shortcut: two languages, as the page has no translated "Show less" to take over. Add more when someone asks.
    function label(expanded) {
        return document.documentElement.lang.split('-')[0] === 'cs'
            ? expanded ? 'Zobrazit méně' : 'Zobrazit více'
            : expanded ? 'Show less' : 'Show more';
    }

    function set(button, expanded) {
        button.setAttribute('aria-expanded', expanded);
        button.firstChild.textContent = label(expanded);
        button.lastChild.className = 'material-icons ' + (expanded ? 'expand_less' : 'expand_more');
    }

    function addButton(details) {
        var button = document.createElement('button');
        var icon = document.createElement('span');
        icon.setAttribute('aria-hidden', 'true');
        button.type = 'button';
        button.className = 'extendedMore emby-button button-flat';
        button.append(document.createElement('span'), icon);
        button.addEventListener('click', function () {
            set(button, button.getAttribute('aria-expanded') !== 'true');
        });
        set(button, false);
        details.before(button);
    }

    var hash = '';
    new MutationObserver(function () {
        document.querySelectorAll('.detailSection > .itemDetailsGroup').forEach(function (details) {
            if (!details.previousElementSibling || !details.previousElementSibling.matches('.extendedMore')) {
                addButton(details);
            }
        });

        // The web client reuses the page for other items, and each of them starts collapsed.
        if (hash !== window.location.hash) {
            hash = window.location.hash;
            document.querySelectorAll('.extendedMore[aria-expanded="true"]').forEach(function (button) {
                set(button, false);
            });
        }
    }).observe(document.documentElement, { childList: true, subtree: true });
})();
