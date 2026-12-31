// Checks the names that the page scripts shorten. Run with: node --test tests/scripts/names.test.js
'use strict';

const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');
const test = require('node:test');

// The scripts keep their functions to themselves, so this hands some of them out before the script ends.
function load(file, names) {
    const source = fs.readFileSync(path.join(__dirname, '../../src/Jellyfin.Plugin.Extended', file), 'utf8');
    const end = source.lastIndexOf('})();');
    const window = { extendedTrackNames: '.selectAudio, .selectSubtitles' };
    const document = { addEventListener() {} };
    const MutationObserver = class { observe() {} };
    return new Function('window', 'document', 'MutationObserver', 'var out; ' + source.slice(0, end) + 'out = { ' + names + ' };' + source.slice(end) + ' return out;')(window, document, MutationObserver);
}

const { edition, renameVersions, resolution } = load('quality-badges.js', 'edition, renameVersions, resolution');
const { nameOf } = load('track-names.js', 'nameOf');

for (const [name, expected] of [
    ['[2160p] Extended', 'Extended'],
    ['Film (2003) - Extended', 'Extended'],
    ['Film (2003) - [Directors Cut]', 'Directors Cut'],
    ['[1080p Extended]', 'Extended'],
    ['Extended - 1080p', 'Extended'],
    ['Film (2003) [tmdbid-123] - Theatrical', 'Theatrical'],
    ['[30th Anniversary]', '30th Anniversary'],
    ['Film (2003) - [1080p]', ''],
    ['[2160p HEVC HDR10+]', ''],
    ['[x265] [DV]', ''],
    ['4K', ''],
    [undefined, '']
]) {
    test('the edition in ' + name, () => assert.strictEqual(edition(name), expected));
}

function versions(...names) {
    const sources = names.map((name, i) => ({ Id: String(i), Name: name, MediaStreams: [{ Type: 'Video', DisplayTitle: '4K HEVC' }] }));
    const options = names.map((name, i) => ({ value: String(i), textContent: name }));
    renameVersions(options, sources);
    return options.map(option => option.textContent);
}

test('only a version without an edition is called Standard', () => {
    assert.deepStrictEqual(versions('[2160p] Extended', '[Directors Cut]', '[1080p]'), ['Extended', 'Directors Cut', 'Standard']);
});

test('versions that would get the same name keep the full one', () => {
    assert.deepStrictEqual(versions('[2160p] Extended', '[1080p] Extended'), ['[2160p] Extended', '[1080p] Extended']);
    assert.deepStrictEqual(versions('[2160p]', '[1080p]'), ['[2160p]', '[1080p]']);
});

test('the resolution counts the width of wide films', () => {
    assert.strictEqual(resolution({ Width: 3840, Height: 1600 }), '4K');
    assert.strictEqual(resolution({ Width: 1440, Height: 1080 }), 'FHD');
    assert.strictEqual(resolution({ Width: 720, Height: 576 }), 'SD');
    assert.strictEqual(resolution({}), undefined);
});

function names(...streams) {
    const used = {};
    return streams.map(stream => nameOf(stream, streams, used));
}

test('subtitles get the code, their notes and a number where two are the same', () => {
    const subtitle = (Language, more) => ({ Type: 'Subtitle', Language, ...more });
    assert.deepStrictEqual(
        names(subtitle('eng'), subtitle('cze'), subtitle('eng', { IsForced: true, IsHearingImpaired: true }), subtitle('eng'), subtitle(undefined)),
        ['EN', 'CS', 'EN (Forced, SDH)', 'EN 2', null]);
});

test('audio gets the code and the channels, unless two share a language', () => {
    const audio = (Language, more) => ({ Type: 'Audio', Language, ChannelLayout: '5.1(side)', ...more });
    assert.deepStrictEqual(names(audio('eng', { IsDefault: true }), audio('cze', { ChannelLayout: 'stereo' })), ['EN 5.1 (Default)', 'CS Stereo']);
    assert.deepStrictEqual(names(audio('eng'), audio('eng')), [null, null]);
});
