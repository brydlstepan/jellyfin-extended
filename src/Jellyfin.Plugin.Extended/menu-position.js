// Opens a menu, such as the one behind three dots, right under its button, or right above where there is no room below.
// The web client centres it over the button instead.
(function () {
    'use strict';

    var GAP = 6;
    var EDGE = 10;
    var button = null;

    // A menu can also open without a button, such as from a right click on a card. Those stay where they are.
    // A choice in a menu can open another one, such as the quality in the player. That one belongs to the same button.
    function remember(event) {
        if (!event.target.closest('.actionSheet')) {
            button = event.type === 'click' ? event.target.closest('button') : null;
        }
    }

    ['pointerdown', 'contextmenu', 'click'].forEach(function (type) {
        document.addEventListener(type, remember, true);
    });

    new MutationObserver(function () {
        var menu = document.querySelector('.actionsheet-not-fullscreen:not([data-extended-placed])');
        if (!menu) {
            return;
        }

        menu.setAttribute('data-extended-placed', '');
        var from = button && button.getBoundingClientRect();
        if (!from || !from.width || menu.style.position !== 'fixed') {
            return;
        }

        var top = from.bottom + GAP;
        if (top + menu.offsetHeight + EDGE > window.innerHeight) {
            top = from.top - GAP - menu.offsetHeight;
            if (top < EDGE) {
                return;
            }
        }

        // Level with the button's left side, or with its right side where the window ends too soon.
        var fits = from.left + menu.offsetWidth + EDGE <= document.documentElement.clientWidth;
        menu.style.top = top + 'px';
        menu.style.left = (fits ? from.left : Math.max(EDGE, from.right - menu.offsetWidth)) + 'px';
    }).observe(document.documentElement, { childList: true, subtree: true });
})();
