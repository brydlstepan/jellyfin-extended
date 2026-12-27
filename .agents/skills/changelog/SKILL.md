---
name: changelog
description: Generate a changelog entry or release notes from commit history with type prefixes (`[feat]:` or `feat:`). Use when the user asks for a changelog, release notes, "what changed since vX", or is preparing a release.
---

# Changelog

The changelog is generated from commits on request. Nobody edits it by hand between releases.

## Steps

1. Find the range. Default: last tag to `HEAD` (`git describe --tags --abbrev=0`). If there are no tags, use the whole history and say so. If the user gives a range, use it.
2. If `git-cliff` is installed (`git cliff --version`), run `git cliff <range> --unreleased` (or `--tag <next>` when the user names the version) and use its output, but only when it can read the commits: its default parser reads `feat:` (the `standard` commit style) and drops `[feat]:` (`beauty`) unless a `cliff.toml` has `commit_parsers` that match it.
3. Otherwise read `git log <range> --no-merges --format='%h%x09%s%x09%b'` and group by type yourself:

   | Commit type | Section |
   |-------------|---------|
   | `feat` | Added |
   | `fix` | Fixed |
   | `perf`, `refactor` with visible effect | Changed |
   | anything with `!` before the colon, or `BREAKING CHANGE:` | **Breaking** (first section) |
   | `docs`, `test`, `build`, `ci`, `chore` | leave out, unless the user wants everything |

   The type is written `[feat]:` or `feat:`, depending on the project's commit style. History may mix both; group them the same way.

4. Rewrite each line for a reader who doesn't know the code: what changed for them, not the commit subject word for word.
5. Propose the next version from the commits (SemVer): breaking → major, any `feat` → minor, else patch. Before 1.0.0, breaking → minor.

## Output

Show the entry in this format ([Keep a Changelog](https://keepachangelog.com)):

```markdown
## [1.4.0] - 2026-10-27

### Breaking
- ...

### Added
- ...

### Fixed
- ...
```

Then ask where it goes: prepend to `CHANGELOG.md` (create it if missing), use as the GitHub/GitLab release body, or chat only. Don't create the tag or the release unless asked.
