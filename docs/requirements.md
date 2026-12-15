# Requirements

Jellyfin 12.x plugin. Recently Added in Movies and Recently Added in Shows show movies and episodes that are actually new. A replaced file keeps the added date from the plugin ledger.

| ID | Requirement | Status |
| --- | --- | --- |
| REL-01 | A replaced movie keeps the added date recorded for that movie | Must |
| REL-02 | A replaced episode keeps the added date recorded for that episode | Must |
| REL-03 | A new episode of an existing series keeps its new added date | Must |
| REL-04 | The first run records current Jellyfin dates and does not rewrite them | Must |
| REL-05 | Re-add grace window is configurable. `0` preserves the original date forever | Must |
| REL-06 | A manual Date added edit is kept | Must |
| REL-07 | After an episode restore, the series last-added date is the newest episode date | Must |
| REL-08 | Dashboard page shows status and can reconcile or re-snapshot | Must |
| REL-09 | A library can be excluded | Must |
| REL-10 | GitHub Releases and `manifest.json` install the plugin on Jellyfin 12 | Must |

Identity, in order:

| Kind | Strong key | Fallback key |
| --- | --- | --- |
| Movie | IMDb, TMDb, TVDb, Wikidata | Movie folder, then `title + year` |
| Episode | Episode provider id, or series provider id plus season and episode | Series folder plus season and episode |

A provider id that does not match will not attach to a different item that already has a provider id. `TmdbCollection` is not an identity key.

The ledger is JSON at `ledger.json` in the plugin data folder. A file that cannot be parsed is left in place.
