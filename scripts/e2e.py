#!/usr/bin/env python3
"""Run Jellyfin with the plugin and check replaced files keep their added date."""

from __future__ import annotations

import json
import shutil
import subprocess
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DLL = ROOT / "Jellyfin.Plugin.ActuallyRecentlyAdded" / "bin" / "Release" / "net10.0" / "Jellyfin.Plugin.ActuallyRecentlyAdded.dll"
PORT = 18096
BASE = f"http://127.0.0.1:{PORT}"
CONTAINER = "ara-e2e"
PASSWORD = "test-password-12345"
FFMPEG = "/usr/lib/jellyfin-ffmpeg/ffmpeg"


def main() -> None:
    if not DLL.is_file():
        raise SystemExit(f"Missing {DLL}. Build the Release plugin first.")

    # /tmp is a small tmpfs. Jellyfin 12 refuses to start when the data directory has under 2 GiB free.
    temp = ROOT / ".e2e"
    remove_tree(temp)
    temp.mkdir()
    try:
        for name in ("config", "cache", "media"):
            (temp / name).mkdir()
        plugin_dir = temp / "config" / "plugins" / "ActuallyRecentlyAdded"
        plugin_dir.mkdir(parents=True)
        shutil.copy2(DLL, plugin_dir / DLL.name)
        for path in temp.rglob("*"):
            path.chmod(0o777)
        temp.chmod(0o777)
        for name in ("config", "cache", "media"):
            (temp / name).chmod(0o777)

        subprocess.run(["docker", "rm", "-f", CONTAINER], check=False, capture_output=True)
        subprocess.run(
            [
                "docker", "run", "-d", "--name", CONTAINER,
                "-p", f"{PORT}:8096",
                "-e", "TZ=Etc/UTC",
                "-v", f"{temp / 'config'}:/config",
                "-v", f"{temp / 'cache'}:/cache",
                "-v", f"{temp / 'media'}:/media",
                "jellyfin/jellyfin:latest",
            ],
            check=True,
        )
        wait_until(server_ready, "Jellyfin health", 180)
        finish_startup()
        token, user_id = authenticate()
        wait_until(
            lambda: plugin_is_active(token),
            "plugin Active",
            90,
        )
        wait_until(
            lambda: pick(request("GET", "/ActuallyRecentlyAdded/Status", token=token)[1], "BaselineSeeded") is True,
            "startup snapshot",
            90,
        )

        for library_name in ("movies", "shows"):
            library_path = temp / "media" / library_name
            library_path.mkdir(parents=True)
            library_path.chmod(0o777)
        movies = create_library(token, "Movies", "movies", "/media/movies")
        shows = create_library(token, "Shows", "tvshows", "/media/shows")
        encode(temp, "movies/Inception (2010)/Inception (2010) - 1080p.mkv")
        encode(temp, "shows/First Show/Season 01/First Show S01E01.mkv")
        refresh(token)
        inception = wait_item(token, "Movie", "Inception (2010) - 1080p.mkv", 120)
        first_episode = wait_item(token, "Episode", "First Show S01E01.mkv", 120)
        first_show = wait_item(token, "Series", "First Show", 30)
        inception_date = parse_dt(inception["DateCreated"])
        first_episode_date = parse_dt(first_episode["DateCreated"])
        first_show_date = parse_dt(first_show.get("DateLastMediaAdded") or first_episode["DateCreated"])

        time.sleep(3)
        (temp / "media" / "movies" / "Inception (2010)" / "Inception (2010) - 1080p.mkv").unlink()
        encode(temp, "movies/Inception (2010)/Inception (2010) - 2160p.mkv")
        encode(temp, "movies/Arrival (2016)/Arrival (2016) - 1080p.mkv")
        (temp / "media" / "shows" / "First Show" / "Season 01" / "First Show S01E01.mkv").unlink()
        encode(temp, "shows/First Show/Season 01/First Show S01E01 Proper.mkv")
        encode(temp, "shows/Second Show/Season 01/Second Show S01E01.mkv")
        refresh(token)

        replaced_movie = wait_dated(token, "Movie", "Inception", inception_date, 150)
        new_movie = wait_item(token, "Movie", "Arrival (2016)", 30)
        replaced_episode = wait_dated(token, "Episode", "First Show", first_episode_date, 30)
        new_episode = wait_item(token, "Episode", "Second Show", 30)
        replaced_show = wait_item(token, "Series", "First Show", 30)

        new_movie_date = parse_dt(new_movie["DateCreated"])
        new_episode_date = parse_dt(new_episode["DateCreated"])
        if new_movie_date <= inception_date:
            raise SystemExit(f"Arrival was not newer than Inception: {new_movie_date} vs {inception_date}")
        if new_episode_date <= first_episode_date:
            raise SystemExit(f"Second Show was not newer than First Show: {new_episode_date} vs {first_episode_date}")
        assert_close("Inception", parse_dt(replaced_movie["DateCreated"]), inception_date)
        assert_close("First Show episode", parse_dt(replaced_episode["DateCreated"]), first_episode_date)
        show_date = parse_dt(replaced_show.get("DateLastMediaAdded") or replaced_show["DateCreated"])
        if show_date > new_episode_date:
            raise SystemExit(f"First Show last-added {show_date} moved past Second Show {new_episode_date}")
        assert_close("First Show series date", show_date, first_show_date)

        assert_latest(token, user_id, movies, "Arrival")
        assert_latest(token, user_id, shows, "Second Show")
        page = request("GET", "/web/ConfigurationPage?name=ActuallyRecentlyAdded", token=token, json_body=False)
        if b"Actually Recently Added" not in page:
            raise SystemExit("Configuration page did not include the plugin title")
        print("End-to-end check passed.")
    except BaseException:
        print(subprocess.run(["docker", "logs", "--tail", "200", CONTAINER], check=False, capture_output=True, text=True).stdout)
        print(subprocess.run(["docker", "logs", "--tail", "200", CONTAINER], check=False, capture_output=True, text=True).stderr)
        raise
    finally:
        subprocess.run(["docker", "rm", "-f", CONTAINER], check=False, capture_output=True)
        remove_tree(temp)


def remove_tree(path: Path) -> None:
    if not path.exists():
        return
    subprocess.run(
        [
            "docker", "run", "--rm",
            "-v", f"{path}:/work",
            "--entrypoint", "sh",
            "jellyfin/jellyfin:latest",
            "-c", "chmod -R a+rwX /work && find /work -mindepth 1 -delete",
        ],
        check=False,
        capture_output=True,
    )
    shutil.rmtree(path, ignore_errors=True)


def finish_startup() -> None:
    deadline = time.time() + 90
    while time.time() < deadline:
        try:
            status, _ = request("GET", "/Startup/User", allow=(200, 404, 503))
        except (OSError, urllib.error.URLError):
            time.sleep(2)
            continue
        if status != 200:
            time.sleep(2)
            continue
        updated, _ = request(
            "POST",
            "/Startup/User",
            {"Name": "admin", "Password": PASSWORD},
            allow=(204, 400, 403),
        )
        if updated != 204:
            raise SystemExit(f"Could not set the startup user: {updated}")
        request("POST", "/Startup/Complete", allow=(204, 200))
        return
    raise SystemExit("Startup wizard did not finish")


def authenticate() -> tuple[str, str]:
    _, payload = request(
        "POST",
        "/Users/AuthenticateByName",
        {"Username": "admin", "Pw": PASSWORD},
    )
    token = payload["AccessToken"]
    return token, payload["User"]["Id"]


def plugin_is_active(token: str) -> bool:
    _, plugins = request("GET", "/Plugins", token=token)
    for plugin in plugins:
        if plugin.get("Name") == "Actually Recently Added":
            if plugin.get("Status") != "Active":
                raise SystemExit(f"Plugin status is {plugin.get('Status')}: {plugin}")
            return True
    return False


def create_library(token: str, name: str, collection_type: str, path: str) -> str:
    options = {
        "LibraryOptions": {
            "EnableRealtimeMonitor": False,
            "EnableInternetProviders": False,
            "EnableLUFSScan": False,
            "EnableChapterImageExtraction": False,
            "ExtractChapterImagesDuringLibraryScan": False,
            "EnableTrickplayImageExtraction": False,
            "ExtractTrickplayImagesDuringLibraryScan": False,
        }
    }
    query = urllib.parse.urlencode(
        {
            "name": name,
            "collectionType": collection_type,
            "paths": path,
            "refreshLibrary": "false",
        }
    )
    request("POST", f"/Library/VirtualFolders?{query}", options, token=token, allow=(204,))
    _, folders = request("GET", "/Library/VirtualFolders", token=token)
    for folder in folders:
        if folder.get("Name") == name:
            return folder["ItemId"]
    raise SystemExit(f"Library {name} was not created: {folders}")


def encode(temp: Path, relative: str) -> None:
    target = temp / "media" / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    target.parent.chmod(0o777)
    container_path = "/media/" + relative
    subprocess.run(
        [
            "docker", "exec", CONTAINER, FFMPEG, "-y",
            "-f", "lavfi", "-i", "color=c=black:s=160x120:d=1",
            "-c:v", "libx264", "-pix_fmt", "yuv420p", "-preset", "ultrafast",
            container_path,
        ],
        check=True,
        capture_output=True,
    )


def refresh(token: str) -> None:
    request("POST", "/Library/Refresh", token=token, allow=(204, 200))


def wait_item(token: str, kind: str, needle: str, timeout: int) -> dict:
    found: dict | None = None

    def ready() -> bool:
        nonlocal found
        found = find_item(token, kind, needle)
        return found is not None

    wait_until(ready, f"{kind} containing {needle}", timeout)
    assert found is not None
    return found


def wait_dated(token: str, kind: str, needle: str, expected: datetime, timeout: int) -> dict:
    found: dict | None = None

    def ready() -> bool:
        nonlocal found
        found = find_item(token, kind, needle)
        if found is None:
            return False
        return abs((parse_dt(found["DateCreated"]) - expected).total_seconds()) <= 5

    wait_until(ready, f"{kind} {needle} keeping its original date", timeout)
    assert found is not None
    return found


def find_item(token: str, kind: str, needle: str) -> dict | None:
    query = urllib.parse.urlencode(
        {
            "Recursive": "true",
            "IncludeItemTypes": kind,
            "Fields": "DateCreated,Path,DateLastMediaAdded",
        }
    )
    _, payload = request("GET", f"/Items?{query}", token=token)
    for item in payload.get("Items") or []:
        haystack = f"{item.get('Name', '')} {item.get('Path', '')}"
        if needle in haystack:
            return item
    return None


def assert_latest(token: str, user_id: str, library_id: str, needle: str) -> None:
    query = urllib.parse.urlencode(
        {
            "ParentId": library_id,
            "Limit": "5",
            "Fields": "DateCreated,Path",
        }
    )
    _, items = request("GET", f"/Users/{user_id}/Items/Latest?{query}", token=token)
    if not items:
        raise SystemExit(f"Latest list for {library_id} was empty")
    first = items[0]
    haystack = f"{first.get('Name', '')} {first.get('Path', '')} {first.get('SeriesName', '')}"
    if needle not in haystack:
        raise SystemExit(f"Latest first item was {haystack!r}, expected {needle!r}. Full list: {items}")


def assert_close(label: str, actual: datetime, expected: datetime) -> None:
    if abs((actual - expected).total_seconds()) > 5:
        raise SystemExit(f"{label} date {actual.isoformat()} did not stay {expected.isoformat()}")


def server_ready() -> bool:
    try:
        body = request("GET", "/health", allow=(200, 503), json_body=False)
    except (OSError, urllib.error.URLError, SystemExit):
        return False
    text = body.decode(errors="replace") if isinstance(body, (bytes, bytearray)) else str(body)
    return "Healthy" in text and "Degraded" not in text and "Unhealthy" not in text


def wait_until(predicate, label: str, timeout: int) -> None:
    deadline = time.time() + timeout
    last_error = ""
    while time.time() < deadline:
        try:
            if predicate():
                return
        except (OSError, urllib.error.URLError) as error:
            last_error = str(error)
        time.sleep(2)
    raise SystemExit(f"Timed out waiting for {label}. {last_error}")


def request(method: str, path: str, body=None, token: str | None = None, allow=(200, 204), json_body: bool = True):
    data = None if body is None else json.dumps(body).encode()
    headers = {
        "Accept": "application/json",
        "Authorization": authorization(token),
    }
    if body is not None:
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(BASE + path, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=60) as response:
            raw = response.read()
            status = response.status
    except urllib.error.HTTPError as error:
        raw = error.read()
        status = error.code
        if status not in allow:
            raise SystemExit(f"{method} {path} failed: {status} {raw[:1000]!r}")
    if status not in allow:
        raise SystemExit(f"{method} {path} returned {status}: {raw[:1000]!r}")
    if not json_body:
        return raw
    if not raw:
        return status, None
    return status, json.loads(raw)


def authorization(token: str | None) -> str:
    header = 'MediaBrowser Client="E2E", Device="e2e", DeviceId="e2e-actually-recently-added", Version="1.0.0"'
    if token:
        header += f', Token="{token}"'
    return header


def parse_dt(value: str) -> datetime:
    if value.endswith("Z"):
        value = value[:-1] + "+00:00"
    parsed = datetime.fromisoformat(value)
    if parsed.tzinfo is None:
        parsed = parsed.replace(tzinfo=timezone.utc)
    return parsed.astimezone(timezone.utc)


def pick(payload, name: str):
    if not isinstance(payload, dict):
        return None
    if name in payload:
        return payload[name]
    camel = name[:1].lower() + name[1:]
    return payload.get(camel)


if __name__ == "__main__":
    main()
