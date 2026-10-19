"""Finite alternating old/new worker benchmark; no source pixels or document text are saved."""
import argparse
import json
import pathlib
import statistics
import struct
import subprocess
import threading
import time


class Worker:
    def __init__(self, path):
        self.process = subprocess.Popen([path, "--stdio"], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                        stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)
        self.deadline = threading.Timer(120, self.process.kill)
        self.deadline.start()

    def exact(self, length):
        result = bytearray()
        while len(result) < length:
            part = self.process.stdout.read(length - len(result))
            if not part:
                raise RuntimeError("Owned worker ended prematurely")
            result.extend(part)
        return result

    def render(self, path, page):
        payload = json.dumps(dict(FilePath=path, PageIndex=page, MaxWidth=110, MaxHeight=110,
                                  SourceCodePage=65001, Purpose=1)).encode()
        start = time.perf_counter()
        self.process.stdin.write(struct.pack("<i", len(payload)) + payload)
        self.process.stdin.flush()
        size = struct.unpack("<i", self.exact(4))[0]
        if not 0 < size <= 8192:
            raise RuntimeError("Unbounded header")
        reply = json.loads(self.exact(size))
        if reply.get("Error"):
            raise RuntimeError(reply["Error"])
        if not 0 < reply["ByteCount"] <= 110 * 110 * 4:
            raise RuntimeError("Unbounded frame")
        self.exact(reply["ByteCount"])
        return {"Page": page, "WallMs": (time.perf_counter() - start) * 1000, "CodecMs": reply["DecodeMilliseconds"]}

    def close(self):
        self.deadline.cancel()
        self.process.stdin.close()
        try:
            self.process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            self.process.kill()
            self.process.wait()
        self.process.stdout.close()


def main():
    parser = argparse.ArgumentParser()
    for name in ("before", "after", "input", "output"):
        parser.add_argument("--" + name, required=True)
    args = parser.parse_args()
    workers = []
    try:
        workers.append(Worker(args.before))
        workers.append(Worker(args.after))
        rows = [[], []]
        for worker in workers:
            for page in range(3):
                worker.render(args.input, page)
        for repeat in range(3):
            for page in range(100):
                for which in ([0, 1] if (repeat + page) % 2 == 0 else [1, 0]):
                    rows[which].append(dict(Round=repeat, **workers[which].render(args.input, page)))
        summary = {name: {"Samples": len(data), "MedianWallMs": statistics.median(r["WallMs"] for r in data),
                          "MedianCodecMs": statistics.median(r["CodecMs"] for r in data),
                          "RoundTotalsMs": [sum(r["WallMs"] for r in data if r["Round"] == n) for n in range(3)]}
                   for name, data in zip(("Before", "After"), rows)}
        pathlib.Path(args.output).write_text(json.dumps(dict(Summary=summary, Samples=rows), indent=2), encoding="utf-8")
        print(json.dumps(summary))
    finally:
        for worker in workers:
            worker.close()


if __name__ == "__main__":
    main()
