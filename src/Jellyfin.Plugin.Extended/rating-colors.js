// Colours ratings by how high they are. CSS can't read a number out of the text, so this marks each one with its colour.
(function () {
    'use strict';

    var RATINGS = '.starRatingContainer:not([data-extended-rating]), .mediaInfoCriticRating:not([data-extended-rating])';

    // Takes a rating out of ten. The bounds belong to the lower colour.
    function colorOf(rating) {
        return rating <= 5 ? 'red' : rating <= 6.5 ? 'orange' : rating <= 7.5 ? 'yellow' : 'green';
    }

    function mark() {
        document.querySelectorAll(RATINGS).forEach(function (element) {
            var rating = parseFloat(element.textContent.replace(',', '.'));
            if (!isNaN(rating)) {
                // Critics rate out of a hundred.
                element.setAttribute('data-extended-rating', colorOf(element.classList.contains('mediaInfoCriticRating') ? rating / 10 : rating));
            }
        });
    }

    // The web client writes a new element for each rating instead of changing the old one's text.
    new MutationObserver(mark).observe(document.documentElement, { childList: true, subtree: true });
})();
