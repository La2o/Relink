# Contributing to Relink

Relink was created by [La2o](https://github.com/La2o). The [contributor agreement](CLA.md) allows the maintainer to include accepted work in paid licenses. Contributors retain their rights and receive credit. Contributions are unpaid.

Each contributor must post the following statement from their own account on the pull request, naming the contribution. Retain the account ID, time, PR, commit IDs and exact agreement digest with the review.

> I have read and agree to the Relink Contributor License Agreement 1.0 for my contributions to this pull request.

## Share a format pack

For JSON and XML projects with relative paths, start with [Create a pack](docs/Formats.md#build-a-pack-from-a-sample) and save a copy. Include a small original sample, an unrelated field that should stay untouched and a list of gaps. Check a practice move and undo on a copy before recommending repairs.

## Add a format reader

Implement `IProjectReader` in `src/Relink.Core/Readers`. Register the reader in `Scanner.Builtins` and assign unique extensions. Return references with the stored value, field, path style and uncertainty flag. Use `Paths.Local` for ordinary filesystem paths. Readers process bounded, forward-only streams. Keep them offline, read-only and independent of application installations. Never execute project code.

Add a synthetic example and a negative case to `tests/Relink.Tests`. Include malformed files, missing paths, moving a whole project and relevant encoding or compression variants. Run the commands in the README. Document unsupported versions and ambiguous fields. Keep personal project files and machine paths out of the repository.
