"""Read-only corpus validation through actual isolated worker protocols; no SQL/UI/outbox.

Reports contain scalar diagnostics/geometry, never annotation labels/text or source bytes.
Every worker is sequential, owned, finite, and killed/reaped on timeout. Originals are hashed
before/after; temporary prepared copies live outside the corpus in the requested output folder.
"""
import argparse
import hashlib
import json
import pathlib
import struct
import subprocess
import time


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def worker(executable, mode, request, timeout):
    data = json.dumps(request, ensure_ascii=True).encode()
    with subprocess.Popen([str(executable), mode], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                          stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW) as process:
        try:
            raw, _ = process.communicate(struct.pack("<i", len(data)) + data, timeout=timeout)
        except subprocess.TimeoutExpired:
            process.kill()
            process.communicate()
            return {"Error": "Timeout"}, []
        replies, offset = [], 0
        while offset < len(raw):
            if len(raw) - offset < 4:
                return {"Error": "TruncatedReply", "ExitCode": process.returncode}, []
            length = struct.unpack_from("<i", raw, offset)[0]
            offset += 4
            if not 0 < length <= 512 * 1024 or offset + length > len(raw):
                return {"Error": "InvalidReply", "ExitCode": process.returncode}, []
            reply = json.loads(raw[offset:offset + length])
            offset += length
            if "ByteCount" in reply:
                size = reply["ByteCount"]
                if size != reply["Width"] * reply["Height"] * 4 or offset + size != len(raw):
                    return {"Error": "InvalidFrame", "ExitCode": process.returncode}, []
                reply["PixelSha256"] = hashlib.sha256(raw[offset:offset + size]).hexdigest()
                offset += size
            replies.append(reply)
        final = replies[-1] if replies else {"Error": "WorkerExit"}
        # Do not retain private annotation metadata in diagnostic reports.
        if mode == "--annotations-once-stdio":
            return {k: final.get(k) for k in ("Kind", "Count", "HasOpaqueContent", "Error")}, []
        return final, replies


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--worker", type=pathlib.Path, required=True)
    parser.add_argument("--output", type=pathlib.Path, required=True)
    parser.add_argument("--corpus", type=pathlib.Path, action="append", required=True)
    parser.add_argument("--all-pages", action="store_true")
    parser.add_argument("--timeout", type=int, default=20)
    parser.add_argument("--source-code-page", type=int, default=65001)
    args = parser.parse_args()
    output = args.output.resolve()
    if any(output == root.resolve() or root.resolve() in output.parents for root in args.corpus):
        raise ValueError("Output must be outside the corpus")
    output.mkdir(parents=True, exist_ok=False)
    rows = []
    for root in args.corpus:
        for source in sorted(root.resolve().rglob("*")):
            if not source.is_file() or source.suffix.lower() not in (".pdf", ".tif", ".tiff"):
                continue
            before = digest(source)
            started = time.monotonic()
            prepared = output / (str(len(rows)) + source.suffix)
            fmt = "PDF" if source.suffix.lower() == ".pdf" else "TIF"
            preparation, batches = worker(args.worker, "--prepare-stdio", {
                "SourcePath": str(source), "PreparedPath": str(prepared), "ExpectedFormat": fmt,
                "ExpectedBytes": source.stat().st_size}, args.timeout)
            pages = [page for batch in batches if batch.get("Kind") == "Pages" for page in batch["Pages"]]
            checks = []
            indices = range(len(pages)) if args.all_pages and pages else [0]
            for index in indices:
                for purpose in (0, 1):
                    reply, _ = worker(args.worker, "--stdio", {
                        "FilePath": str(source), "PageIndex": index, "MaxWidth": 512, "MaxHeight": 512,
                        "SourceCodePage": args.source_code_page, "ExpectedFormat": fmt, "ExpectedBytes": source.stat().st_size,
                        "ExpectedPages": len(pages),
                        "Purpose": purpose}, args.timeout)
                    checks.append({"Page": index, "Mode": "Page" if purpose == 0 else "Thumbnail", "Reply": reply})
                if pages:
                    reply, _ = worker(args.worker, "--annotations-once-stdio", {
                        "FilePath": str(source), "ExpectedBytes": source.stat().st_size, "Format": fmt,
                        "ExpectedPages": len(pages), "Page": pages[index], "SourceCodePage": args.source_code_page}, args.timeout)
                    checks.append({"Page": index, "Mode": "Layers", "Reply": reply})
            row = {"Corpus": root.name, "File": source.name, "Bytes": source.stat().st_size,
                   "Sha256": before, "SourceUnchanged": before == digest(source), "Preparation": preparation,
                   "Geometry": pages, "Checks": checks, "SourceCodePage": args.source_code_page,
                   "ElapsedMs": round((time.monotonic() - started) * 1000)}
            rows.append(row)
            (output / "results.json").write_text(json.dumps(rows, ensure_ascii=True, indent=2), encoding="utf-8")
            summary = [(check["Mode"], check["Reply"].get("Error") or "OK") for check in checks]
            print(json.dumps({"File": source.name, "Preparation": preparation.get("Error") or "OK",
                              "Pages": len(pages), "Checks": summary}), flush=True)
            if prepared.exists():
                prepared.unlink()  # Only this invocation's exact exclusively-created private copy.
    return 0 if all(row["SourceUnchanged"] for row in rows) else 2


if __name__ == "__main__":
    raise SystemExit(main())
