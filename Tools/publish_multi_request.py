#!/usr/bin/env python3

import argparse
import requests
import os
import subprocess
from typing import Iterable

from publish_cdn_config import get_cdn_url

RELEASE_DIR = "release"

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--fork-id", default=os.environ.get("FORK_ID"))

    args = parser.parse_args()
    fork_id = args.fork_id
    if not fork_id:
        parser.error("--fork-id or FORK_ID is required")
    cdn_url = get_cdn_url()
    publish_token = os.environ["PUBLISH_TOKEN"]
    version = os.environ["GITHUB_SHA"]

    session = requests.Session()
    session.headers = {
        "Authorization": f"Bearer {publish_token}",
    }

    print(f"Starting publish on Robust.Cdn for version {version}")

    data = {
        "version": version,
        "engineVersion": get_engine_version(),
    }
    headers = {
        "Content-Type": "application/json"
    }
    resp = session.post(f"{cdn_url}fork/{fork_id}/publish/start", json=data, headers=headers)
    resp.raise_for_status()
    print("Publish successfully started, adding files...")

    for file in get_files_to_publish():
        print(f"Publishing {file}")
        with open(file, "rb") as f:
            headers = {
                "Content-Type": "application/octet-stream",
                "Robust-Cdn-Publish-File": os.path.basename(file),
                "Robust-Cdn-Publish-Version": version
            }
            resp = session.post(f"{cdn_url}fork/{fork_id}/publish/file", data=f, headers=headers)

        resp.raise_for_status()

    print("Successfully pushed files, finishing publish...")

    data = {
        "version": version
    }
    headers = {
        "Content-Type": "application/json"
    }
    resp = session.post(f"{cdn_url}fork/{fork_id}/publish/finish", json=data, headers=headers)
    resp.raise_for_status()

    print("SUCCESS!")


def get_files_to_publish() -> Iterable[str]:
    for file in os.listdir(RELEASE_DIR):
        yield os.path.join(RELEASE_DIR, file)


def get_engine_version() -> str:
    proc = subprocess.run(["git", "describe","--tags", "--abbrev=0"], stdout=subprocess.PIPE, cwd="RobustToolbox", check=True, encoding="UTF-8")
    tag = proc.stdout.strip()
    assert tag.startswith("v")
    return tag[1:] # Cut off v prefix.


if __name__ == '__main__':
    main()
