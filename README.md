# Actually Recently Added

Jellyfin plugin that keeps **Recently Added in Movies** and **Recently Added in Shows** limited to media that is actually new.

Replacing a movie or episode file gives that file a new Jellyfin item id and a new added date. Radarr and Sonarr do this on quality upgrades. The plugin remembers the first date it saw for that movie or episode and writes it back. A new episode of a show you already have keeps its new date.

| Item | Requirement |
| --- | --- |
| Server | Jellyfin 12.0 or newer |
| Runtime | .NET 10 |
| Plugin id | `9bbc9250-ab57-40fd-96ba-a71991403bc0` |

## Install

1. In Jellyfin, open **Dashboard → Plugins → Repositories → Add**.
2. Set the repository URL to:

```text
https://raw.githubusercontent.com/TheNathanSpace/Jellyfin-Actually-Recently-Added/main/manifest.json
```

3. Install **Actually Recently Added** from the catalog and restart Jellyfin.

The first start records the added dates already stored in Jellyfin. It does not change them. Upgrades that already moved an item to the front of Recently Added stay where they are. Later file replacements keep the snapshotted date.

## Settings

Dashboard → Plugins → Actually Recently Added.

| Setting | Behavior |
| --- | --- |
| Enabled | Turns automatic tracking and restoration on |
| Track movies / Track episodes | Limits which item types are remembered |
| Update each series to the real latest episode date | Recalculates a series' last-added date after an episode date is restored |
| Re-add grace window | `0` keeps the original date forever. Any other number treats a re-add after that many days as new |
| Libraries | Unchecked libraries are ignored |
| Reconcile now | Writes remembered dates back onto items that drifted |
| Reset and snapshot current dates | Forgets the ledger and records the dates Jellyfin has now |

A manual change to an item's **Date added** field is kept.

The ledger is `ledger.json` in the plugin data folder under Jellyfin's plugins directory.

## Develop

```bash
dotnet test -c Release
```

GitHub Actions runs the same test project on pushes and pull requests. A `v*` tag builds `actually-recently-added_<version>.zip`, publishes a GitHub release, and updates `manifest.json`.

`docker-compose.yaml` runs Jellyfin with `artifacts/plugin` mounted as the plugin directory. Build first:

```bash
dotnet build Jellyfin.Plugin.ActuallyRecentlyAdded/Jellyfin.Plugin.ActuallyRecentlyAdded.csproj -c Release
mkdir -p artifacts/plugin
cp Jellyfin.Plugin.ActuallyRecentlyAdded/bin/Release/net10.0/Jellyfin.Plugin.ActuallyRecentlyAdded.dll artifacts/plugin/
docker compose up
```

Open `http://localhost:8096`. `TZ` defaults to `Etc/UTC`.

End-to-end check against a temporary Jellyfin container:

```bash
python3 scripts/e2e.py
```

## License

[GNU General Public License v2.0](LICENSE)
