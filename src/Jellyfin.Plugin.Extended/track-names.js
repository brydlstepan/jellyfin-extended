// Shortens the audio and subtitle names on an item's page to the language's code such as EN. The open list adds the channels
// and a note such as default or forced; the closed one shows only the code. The player's menus get the names of the open list.
// The page sets window.extendedTrackNames to the lists to shorten: .selectAudio, .selectSubtitles or both.
(function () {
    'use strict';

    var OPTIONS = ':is(' + window.extendedTrackNames + ') option:not([data-extended-name])';

    // Files say eng, cze or ces. The browser knows the two letters for them: EN and CS.
    function codeOf(language) {
        try {
            return Intl.getCanonicalLocales(language)[0].toUpperCase();
        } catch (error) {
            return null;
        }
    }

    // A layout such as 5.1(side) only says where the speakers stand.
    function channelsOf(stream) {
        var layout = (stream.ChannelLayout || '').replace(/\(.*/, '');
        return layout && ' ' + layout.charAt(0).toUpperCase() + layout.slice(1);
    }

    function shortName(stream) {
        var language = stream.Language ? codeOf(stream.Language) : stream.LocalizedUndefined;
        if (!language) {
            return null;
        }

        if (stream.Type === 'Audio') {
            return language + channelsOf(stream) + (stream.IsDefault ? ' (' + (stream.LocalizedDefault || 'Default') + ')' : '');
        }

        var notes = [];
        if (stream.IsForced) {
            notes.push(stream.LocalizedForced || 'Forced');
        }

        if (stream.IsHearingImpaired) {
            notes.push('SDH');
        }

        return language + (notes.length ? ' (' + notes.join(', ') + ')' : '');
    }

    // The short name of one of an item's tracks, or null where the full one has to stay. Used counts the names given so far.
    function nameOf(stream, streams, used) {
        var name = shortName(stream);

        // Audio in the same language differs in what the short name leaves out, such as a commentary, so it stays in full.
        if (!name || (stream.Type === 'Audio' && streams.some(function (s) {
            return s !== stream && s.Type === 'Audio' && s.Language === stream.Language;
        }))) {
            return null;
        }

        // Two subtitles can share a language, so number the later ones.
        var key = stream.Type + name;
        used[key] = (used[key] || 0) + 1;
        return used[key] > 1 ? name + ' ' + used[key] : name;
    }

    // The text that covers a list's own. It starts empty, which hides the list until the short name is known.
    function coverOf(select) {
        var chosen = select.previousElementSibling;
        if (!chosen || !chosen.matches('.extendedChosen')) {
            chosen = document.createElement('span');
            chosen.className = 'extendedChosen';
            chosen.setAttribute('aria-hidden', 'true');
            select.before(chosen);
        }

        return chosen;
    }

    // A list shows the chosen option's text, so the code covers it. Without a code the list shows its own text again.
    function showChosen(select) {
        var option = select.selectedOptions[0];
        var chosen = coverOf(select);
        if (!option || !select.querySelector('[data-extended-code]')) {
            chosen.remove();
            return;
        }

        var style = getComputedStyle(select);
        chosen.style.font = style.font;
        chosen.style.color = style.color;
        chosen.style.textIndent = parseFloat(style.paddingInlineStart) + parseFloat(style.borderInlineStartWidth) + 'px';
        chosen.textContent = option.getAttribute('data-extended-code') || option.textContent;
        select.title = option.title || option.textContent;

        // Lets a theme make both lists as wide as the longer text.
        var form = select.closest('.trackSelections');
        form.style.setProperty('--extended-chars', Math.max.apply(null, Array.from(form.querySelectorAll('.extendedChosen'), function (text) {
            return text.textContent.length;
        })));
    }

    function rename(page, options, item) {
        var version = page.querySelector('.selectSource');
        var sources = item.MediaSources || [];
        var source = sources.filter(function (s) {
            return version && s.Id === version.value;
        })[0] || sources[0];
        var streams = source ? source.MediaStreams : [];
        var used = {};
        options.forEach(function (option) {
            // The names have to match too, in case the page has moved on to another item or version meanwhile.
            var type = option.closest('.selectAudio') ? 'Audio' : 'Subtitle';
            var stream = streams.filter(function (s) {
                return s.Type === type && String(s.Index) === option.value && s.DisplayTitle === option.textContent.trim();
            })[0];
            if (stream && type === 'Audio' && shortName(stream)) {
                option.setAttribute('data-extended-code', stream.Language ? codeOf(stream.Language) : shortName(stream));
            }

            var name = stream && nameOf(stream, streams, used);
            if (name) {
                option.title = option.textContent;
                option.textContent = name;
                if (type === 'Subtitle') {
                    option.setAttribute('data-extended-code', option.textContent.replace(/ \(.*\)/, ''));
                }
            }
        });
        page.querySelectorAll(window.extendedTrackNames).forEach(showChosen);
    }

    // The player's address doesn't say what plays, but its heart does. The item is fetched before a menu opens, so the names don't change in sight.
    var playing = {};

    function renameMenu() {
        var entries = Array.from(document.querySelectorAll('.actionSheetMenuItem[data-id]:not([data-extended-name])'));
        if (!entries.length || !playing.item) {
            return;
        }

        // Nothing says which version plays, so take the one with the most of the menu's tracks. Other menus match none.
        var best = { found: [], count: 0 };
        (playing.item.MediaSources || []).forEach(function (source) {
            var streams = source.MediaStreams || [];
            var found = entries.map(function (entry) {
                var text = entry.querySelector('.actionSheetItemText');
                return streams.filter(function (s) {
                    return window.extendedTrackNames.includes(s.Type === 'Audio' ? '.selectAudio' : '.selectSubtitles')
                        && String(s.Index) === entry.getAttribute('data-id') && text && s.DisplayTitle === text.textContent.trim();
                })[0];
            });
            var count = found.filter(Boolean).length;
            if (count > best.count) {
                best = { found: found, count: count, streams: streams };
            }
        });

        var used = {};
        entries.forEach(function (entry, i) {
            entry.setAttribute('data-extended-name', '');
            var name = best.found[i] && nameOf(best.found[i], best.streams, used);
            if (name) {
                entry.title = best.found[i].DisplayTitle;
                entry.querySelector('.actionSheetItemText').textContent = name;
            }
        });
    }

    function followPlayer() {
        var heart = document.querySelector('#videoOsdPage:not(.hide) .btnUserRating[data-id]');
        var id = heart && heart.getAttribute('data-id');
        if (!id) {
            return;
        }

        if (playing.id === id) {
            renameMenu();
            return;
        }

        var next = playing = { id: id };
        Promise.resolve().then(function () {
            return ApiClient.getItem(ApiClient.getCurrentUserId(), id);
        }).then(function (item) {
            next.item = item;
            if (next === playing) {
                renameMenu();
            }
        }).catch(function () {
            // The full names are still there.
        });
    }

    document.addEventListener('change', function (event) {
        if (event.target.matches(window.extendedTrackNames)) {
            showChosen(event.target);
        }
    });

    // The item from the last answer. It has all versions, so choosing another one shows its names at once.
    var last = {};

    // The web client writes new options for each item and version. They don't say which part is the language, so ask the server.
    new MutationObserver(function () {
        followPlayer();
        var options = Array.from(document.querySelectorAll(OPTIONS));
        var id = new URLSearchParams(window.location.hash.split('?')[1]).get('id');
        if (!options.length || !id) {
            return;
        }

        options.forEach(function (option) {
            option.setAttribute('data-extended-name', '');
            coverOf(option.parentElement).textContent = '';
        });
        var page = options[0].closest('.trackSelections');
        if (last.id === id) {
            rename(page, options, last.item);
        }

        Promise.resolve().then(function () {
            return ApiClient.getItem(ApiClient.getCurrentUserId(), id);
        }).then(function (item) {
            last = { id: id, item: item };
            // Newer options are waiting for their own answer.
            if (options[0].isConnected) {
                rename(page, options, item);
            }
        }).catch(function () {
            // The full names are still there, so show them.
            if (options[0].isConnected) {
                page.querySelectorAll(window.extendedTrackNames).forEach(showChosen);
            }
        });
    }).observe(document.documentElement, { childList: true, subtree: true });
})();
