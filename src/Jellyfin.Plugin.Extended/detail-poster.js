// On an item's page on a computer, marks the poster until it's known whether artwork comes, so that it doesn't show and then go.
// Phones need no mark: there the page itself says that artwork is loading. The styles that come with this do the hiding.
(function () {
    'use strict';

    // The same conditions as the web client's: wide windows only, and unless the user turned the details banner off in this browser.
    function hasArtwork(item) {
        return window.innerWidth >= 1000
            && localStorage.getItem(ApiClient.getCurrentUserId() + '-detailsBanner') !== 'false'
            && Boolean((item.BackdropImageTags || []).length || (item.ParentBackdropItemId && (item.ParentBackdropImageTags || []).length));
    }

    var id;
    var artwork;
    new MutationObserver(function () {
        var next = window.location.hash.indexOf('#/details') === 0 && new URLSearchParams(window.location.hash.split('?')[1]).get('id');
        if (next && next !== id && window.ApiClient) {
            id = next;
            // Asked as soon as the address changes, so the answer is usually here before the poster is.
            artwork = Promise.resolve().then(function () {
                return ApiClient.getItem(ApiClient.getCurrentUserId(), next);
            }).then(hasArtwork).catch(function () {
                return false; // the poster shows until artwork does
            });
        }

        if (!artwork || !document.documentElement.classList.contains('layout-desktop')) {
            return;
        }

        // The web client makes a new poster for each item.
        document.querySelectorAll('#itemDetailPage .detailImageContainer .card:not([data-extended-artwork])').forEach(function (poster) {
            poster.setAttribute('data-extended-artwork', 'expected');
            artwork.then(function (expected) {
                if (!expected) {
                    poster.setAttribute('data-extended-artwork', 'none');
                }
            });
        });
    }).observe(document.documentElement, { childList: true, subtree: true });
})();
