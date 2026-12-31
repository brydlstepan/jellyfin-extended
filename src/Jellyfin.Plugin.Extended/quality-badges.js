// On an item's page, shows the video and the chosen audio's channels as badges (such as 4K, DoVi and 5.1) and gives the versions short names.
(function () {
    'use strict';

    var OPTIONS = ':is(.selectVideo, .selectSource) option:not([data-extended-quality])';
    var RANGES = { HDR10: 'HDR10', HDR10Plus: 'HDR10+', HLG: 'HLG', SDR: 'SDR' };

    // Wide films have few lines, so the width counts too.
    function resolution(video) {
        var steps = [['8K', 7600, 4300], ['4K', 3800, 2100], ['QHD', 2500, 1400], ['FHD', 1900, 1000], ['HD', 1200, 700], ['SD', 1, 1]];
        var step = steps.filter(function (s) {
            return video.Width >= s[1] || video.Height >= s[2];
        })[0];
        return step && step[0];
    }

    function badge(text, tip) {
        var element = document.createElement('span');
        element.textContent = text;
        if (tip) {
            // Focusable, so that a tap shows the tip as well.
            element.tabIndex = 0;
            element.setAttribute('role', 'img');
            element.setAttribute('aria-label', text + ', ' + tip);
            element.setAttribute('data-extended-tip', tip);
        }

        return element;
    }

    // The channels of the audio that's chosen, as the last badge.
    function showChannels(badges, audio, source) {
        var stream = source.MediaStreams.filter(function (s) {
            return s.Type === 'Audio' && String(s.Index) === audio.value;
        })[0];
        badges.querySelectorAll('.extendedChannels').forEach(function (old) {
            old.remove();
        });
        if (stream && stream.ChannelLayout) {
            // A layout such as 5.1(side) only says where the speakers stand.
            var layout = stream.ChannelLayout.replace(/\(.*/, '');
            var channels = badge(layout.charAt(0).toUpperCase() + layout.slice(1), (stream.Codec || '').toUpperCase());
            channels.className = 'extendedChannels';
            badges.append(channels);
        }
    }

    function showBadges(select, video, audio, source) {
        var size = resolution(video);
        if (!size) {
            return;
        }

        var badges = document.createElement('div');
        badges.className = 'extendedQuality';
        badges.append(badge(size, (video.Codec || '').toUpperCase()));
        if (/^DOVI(?!Invalid)/.test(video.VideoRangeType)) {
            badges.append(badge('DoVi', video.VideoDoViTitle));
        } else if (RANGES[video.VideoRangeType]) {
            badges.append(badge(RANGES[video.VideoRangeType]));
        }

        select.after(badges);
        if (audio) {
            showChannels(badges, audio, source);
            // The list outlives its options, so this replaces the previous item's handler instead of adding one.
            audio.onchange = function () {
                showChannels(badges, audio, source);
            };
        }
    }

    function videoOf(source) {
        return (source.MediaStreams || []).filter(function (s) {
            return s.Type === 'Video';
        })[0] || {};
    }

    // What's left of a name such as "[2160p] Extended" or "Film (2003) - [Directors Cut]": the edition, or nothing.
    // Brackets hold an edition, technical words or the film's ID on a site.
    function edition(name) {
        return (name || '')
            .replace(/^.*\(\d{4}\)/, '')
            .replace(/\[(?:imdb|tmdb|tvdb)id[^\]]*\]/gi, '')
            .replace(/\[([^\]]*)\]/g, function (all, text) {
                return ' ' + text.replace(/\b(?:HEVC|AVC|AV1|[xh]\.?26[45]|DV|DoVi|SDR|HDR\w*\+?)(?!\w)/gi, '') + ' ';
            })
            .replace(/\b(\d{3,4}[pi]|[48]K)\b/gi, '')
            .replace(/\s+/g, ' ')
            .replace(/^[\s\-\u2013_.]+|[\s\-\u2013_.]+$/g, '');
    }

    function renameVersions(options, sources) {
        var editions = sources.map(function (source) {
            return edition(source.Name);
        });
        var named = editions.some(Boolean);
        var names = sources.map(function (source, i) {
            return named ? editions[i] || 'Standard' : videoOf(source).DisplayTitle;
        });
        options.forEach(function (option) {
            var i = sources.findIndex(function (source) {
                return source.Id === option.value;
            });
            // Two versions with the same name couldn't be told apart, so those keep their full names.
            if (names[i] && names.indexOf(names[i]) === names.lastIndexOf(names[i])) {
                option.title = option.textContent;
                option.textContent = names[i];
            }
        });
    }

    function update(form, item) {
        var sources = item.MediaSources || [];
        var version = form.querySelector('.selectSource');
        var select = form.querySelector('.selectVideo');
        if (version && version.options.length > 1) {
            renameVersions(Array.from(version.options).filter(function (option) {
                return !option.title;
            }), sources);
        }

        var source = sources.filter(function (s) {
            return version && s.Id === version.value;
        })[0] || sources[0];
        // The names have to match too, in case the page has moved on to another item or version meanwhile.
        if (source && select && select.options.length === 1 && !form.querySelector('.extendedQuality')
            && videoOf(source).DisplayTitle === select.options[0].textContent.trim()) {
            showBadges(select, videoOf(source), form.querySelector('.selectAudio'), source);
        }
    }

    // The item from the last answer. It has all versions, so choosing another one shows its texts at once.
    var last = {};

    // The web client writes new options for each item and version, and they are only text, so ask the server for the rest.
    new MutationObserver(function () {
        var options = Array.from(document.querySelectorAll(OPTIONS));
        var id = new URLSearchParams(window.location.hash.split('?')[1]).get('id');
        if (!options.length || !id) {
            return;
        }

        var form = options[0].closest('.trackSelections');
        options.forEach(function (option) {
            option.setAttribute('data-extended-quality', '');
            if (last.id !== id) {
                option.parentElement.setAttribute('data-extended-wait', ''); // hides the list until the short text is known
            }

            if (option.parentElement.matches('.selectVideo')) {
                form.querySelectorAll('.extendedQuality').forEach(function (old) {
                    old.remove();
                });
            }
        });
        if (last.id === id) {
            update(form, last.item);
        }

        Promise.resolve().then(function () {
            return ApiClient.getItem(ApiClient.getCurrentUserId(), id);
        }).then(function (item) {
            last = { id: id, item: item };
            update(form, item);
        }).catch(function () {
            // The full text is still there.
        }).then(function () {
            // Newer options are waiting for their own answer.
            options.forEach(function (option) {
                if (option.isConnected) {
                    option.parentElement.removeAttribute('data-extended-wait');
                }
            });
        });
    }).observe(document.documentElement, { childList: true, subtree: true });
})();
