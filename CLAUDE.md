# Luminance

## Branch names

Name every branch `dev/YYMMDD-Title`: the date the branch is created, then a short title with hyphens between words.

Example: `dev/261222-Combine-Christmas-Tree-Effects`

If a session starts on a branch with an auto-generated name, rename it to this format before pushing.

## Development documents

Read these documents only when a task touches their subject, not at the start of a session:

- `docs/development/architecture.md`: before changing a part you do not know yet, and when adding an effect, a setting, a request or a text.
- `docs/development/decisions.md`: before replacing a technology, a limit or a rule, and when a choice looks strange.
- `docs/development/algorithms.md`: before changing the scan, the map, the effects, the brightness, the user's own pictures or the preview.
- `docs/development/releases.md`: before raising the version, publishing a release, or changing `version.txt` or a workflow in `.github`.

A change that makes one of these documents wrong corrects it in the same commit.
