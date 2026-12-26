#!/usr/bin/env python3
"""Writes Assets/StreamingAssets/Earlier.txt: a fingerprint of every kit the game has ever shipped.

A copy in ~/MindSea/Loadouts that nobody has changed since then gives way to the shipped kit of today.
Run it after the kits in Assets/StreamingAssets/Loadouts have changed and are committed.
"""
import collections, hashlib, pathlib, subprocess, unicodedata

root = pathlib.Path(__file__).resolve().parent.parent
place = "Assets/StreamingAssets/Loadouts"


def git(*words, data=None):
    return subprocess.run(["git", "-c", "core.quotepath=off", *words], cwd=root, input=data, stdout=subprocess.PIPE, check=True).stdout


known = set()
blobs = {}
for commit in git("log", "--format=%H", "--", place).decode().split():
    kits = collections.defaultdict(dict)
    for line in git("ls-tree", "-r", commit, "--", place).decode().splitlines():
        about, path = line.split("\t")
        folder, name = path.split("/")[-2:]
        if name.endswith(".mind"):
            kits[unicodedata.normalize("NFC", folder)][name] = about.split()[2]
    for kit, files in kits.items():
        whole = hashlib.sha256()
        for name in sorted(files):
            if files[name] not in blobs:
                blobs[files[name]] = git("cat-file", "blob", files[name])
            whole.update(name.encode() + b"\0" + blobs[files[name]] + b"\0")
        known.add(kit + " " + whole.hexdigest())
(root / "Assets/StreamingAssets/Earlier.txt").write_text("\n".join(sorted(known)) + "\n", encoding="utf-8")
print(len(known), "kits")
