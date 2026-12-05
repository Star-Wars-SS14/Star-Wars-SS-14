#!/usr/bin/env python3

import argparse
import requests
import os
import subprocess

from publish_cdn_config import get_cdn_url

def main():
    argparse.ArgumentParser().parse_args()
    cdn_url = get_cdn_url()
    GITHUB_TOKEN = os.environ["GITHUB_TOKEN"]
    PUBLISH_TOKEN = os.environ["PUBLISH_TOKEN"]
    ARTIFACT_ID = os.environ["ARTIFACT_ID"]
    GITHUB_REPOSITORY = os.environ["GITHUB_REPOSITORY"]
    VERSION = os.environ["GITHUB_SHA"]
    FORK_ID = os.environ["FORK_ID"]
    print("Fetching artifact URL from API...")
    artifact_url = get_artifact_url(GITHUB_TOKEN, GITHUB_REPOSITORY, ARTIFACT_ID)
    print("Publishing artifact to Robust.Cdn")

    data = {
        "version": VERSION,
        "engineVersion": get_engine_version(),
        "archive": artifact_url
    }
    headers = {
        "Authorization": f"Bearer {PUBLISH_TOKEN}",
        "Content-Type": "application/json"
    }
    resp = requests.post(f"{cdn_url}fork/{FORK_ID}/publish", json=data, headers=headers)
    resp.raise_for_status()
    print("Publish succeeded!")

def get_artifact_url(github_token: str, repository: str, artifact_id: str) -> str:
    headers = {
        "Authorization": f"Bearer {github_token}",
        "X-GitHub-Api-Version": "2022-11-28"
    }
    resp = requests.get(f"https://api.github.com/repos/{repository}/actions/artifacts/{artifact_id}/zip", allow_redirects=False, headers=headers)
    resp.raise_for_status()

    return resp.headers["Location"]

def get_engine_version() -> str:
    proc = subprocess.run(["git", "describe","--tags", "--abbrev=0"], stdout=subprocess.PIPE, cwd="RobustToolbox", check=True, encoding="UTF-8")
    tag = proc.stdout.strip()
    assert tag.startswith("v")
    return tag[1:] # Cut off v prefix.


if __name__ == '__main__':
    main()
