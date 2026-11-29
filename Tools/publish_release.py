# -*- coding: utf-8 -*-
"""Create/update a GitHub Release and upload assets via REST API.

The token comes from git credential manager (`git credential fill`) and is
never printed. Reuses an existing Release for the tag when present; same-named
assets are deleted and re-uploaded. Every upload is size-verified against the
local file.

Usage:
  python Tools/publish_release.py --tag v2.54 --title "v2.54 ..." --body-file notes.md \
      --asset XinSpect.exe=publish-254/XinSpect.exe --asset BlueSquadronBridge.exe=... [--repo owner/name]
"""
import argparse, hashlib, io, json, re, subprocess, sys, time, urllib.request, urllib.error, urllib.parse

def get_token():
    p = subprocess.run(["git", "credential", "fill"], input="protocol=https\nhost=github.com\n\n",
                       capture_output=True, text=True, timeout=30)
    for line in p.stdout.splitlines():
        m = re.match(r"password=(.+)", line)
        if m:
            return m.group(1).strip()
    sys.exit("ERROR: no token from git credential fill")

def api(url, token, method="GET", payload=None, raw=None, content_type=None):
    data = json.dumps(payload).encode() if payload is not None else raw
    req = urllib.request.Request(url, data=data, method=method)
    req.add_header("Authorization", "token " + token)
    if data is not None:
        req.add_header("Content-Type", content_type or "application/json")
    try:
        with urllib.request.urlopen(req, timeout=1800) as r:
            body = r.read()
            return json.loads(body) if body and "json" in (r.headers.get("Content-Type") or "") else body
    except urllib.error.HTTPError as e:
        print(f"HTTP {e.code} {method} {url}\n{e.read().decode()[:400]}", file=sys.stderr)
        raise

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--tag", required=True)
    ap.add_argument("--title", required=True)
    ap.add_argument("--body-file", required=True)
    ap.add_argument("--asset", action="append", default=[])
    ap.add_argument("--prerelease", action="store_true",
                    help="標記為 Pre-release（測試版用；不會蓋掉正式版的 latest）")
    ap.add_argument("--publish-when-complete", action="store_true",
                    help="Upload and verify the entire asset set in a draft before publishing")
    ap.add_argument("--repo", default="Xinglanclever/XinSpect")
    args = ap.parse_args()

    token = get_token()
    base = f"https://api.github.com/repos/{args.repo}"
    body = io.open(args.body_file, encoding="utf-8-sig").read()

    rel = None
    try:
        rel = api(f"{base}/releases/tags/{args.tag}", token)
    except urllib.error.HTTPError as e:
        if e.code != 404:
            raise
    if rel is None and args.publish_when_complete:
        releases = api(f"{base}/releases?per_page=100", token)
        rel = next((r for r in releases if r["tag_name"] == args.tag), None)
    if args.publish_when_complete and rel is not None and not rel["draft"]:
        sys.exit("Refusing to replace assets on an already-published release")
    if rel is None:
        rel = api(f"{base}/releases", token, "POST", {
            "tag_name": args.tag, "name": args.title, "body": body,
            "draft": args.publish_when_complete, "prerelease": bool(args.prerelease), "target_commitish": "main"})
        print(f"created release id={rel['id']}")
    else:
        # Keep the intended tag explicit: publishing a reused draft has returned
        # an auto-generated untagged-* release on this repository.
        patch = {"tag_name": args.tag, "name": args.title, "body": body}
        if args.prerelease:
            patch["prerelease"] = True
        rel = api(f"{base}/releases/{rel['id']}", token, "PATCH", patch)
        print(f"reused release id={rel['id']}")
    if rel["tag_name"] != args.tag:
        sys.exit("Release tag differs from the requested tag")

    expected = {}
    for spec in args.asset:
        name, path = spec.split("=", 1)
        blob = io.open(path, "rb").read()
        expected[name] = (len(blob), "sha256:" + hashlib.sha256(blob).hexdigest())
        query = urllib.parse.urlencode({"name": name})
        last_error = None
        for attempt in range(1, 4):
            # 重試前重新查一次：上一次可能其實已上傳成功，只是等回應時斷線。
            current = {a["name"]: a for a in api(f"{base}/releases/{rel['id']}/assets", token)}
            if name in current:
                if (current[name]["size"], current[name].get("digest")) == expected[name]:
                    up = current[name]
                    break
                api(current[name]["url"], token, "DELETE")
            try:
                up = api(f"https://uploads.github.com/repos/{args.repo}/releases/{rel['id']}/assets?{query}",
                         token, "POST", raw=blob, content_type="application/octet-stream")
                break
            except urllib.error.HTTPError as e:
                if 400 <= e.code < 500:
                    raise
                last_error = e
            except (urllib.error.URLError, TimeoutError, ConnectionError) as e:
                last_error = e
            if attempt == 3:
                raise last_error
            print(f"retry {name} ({attempt}/3): {last_error}", file=sys.stderr)
            time.sleep(15 * attempt)
        print(f"uploaded {name}: {up['size']} bytes (local {len(blob)})")
        assert up["size"] == len(blob), f"SIZE MISMATCH for {name}"

    if args.publish_when_complete:
        actual = {a["name"]: (a["size"], a.get("digest"))
                  for a in api(f"{base}/releases/{rel['id']}/assets", token) if a["state"] == "uploaded"}
        if not expected or actual != expected:
            sys.exit("The draft asset names, sizes or SHA-256 digests differ from the local package")
        rel = api(f"{base}/releases/{rel['id']}", token, "PATCH", {"tag_name": args.tag, "draft": False})
        rel = api(f"{base}/releases/{rel['id']}", token)
        if rel["draft"] or rel["tag_name"] != args.tag:
            sys.exit("Release publication or tag verification failed")
        print(f"Published {rel['html_url']} with {len(actual)} verified assets")

    print("DONE")

if __name__ == "__main__":
    main()
