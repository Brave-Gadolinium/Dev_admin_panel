"""Небольшой тестовый процесс: пишет отметки времени и умеет запускать дочерний."""

from __future__ import annotations

import os
import subprocess
import sys
import time
from pathlib import Path


def heartbeat(path: Path, counter: int) -> None:
    # Уникальное имя временного файла и повтор при кратковременной блокировке
    # антивирусом/индексатором: тестовый процесс не должен падать из-за чтения файла.
    temporary = path.with_name(f"{path.name}.{os.getpid()}.tmp")
    try:
        temporary.write_text(f"{os.getpid()}|{time.time_ns()}|{counter}\n", encoding="ascii")
        os.replace(temporary, path)
    except OSError:
        try:
            temporary.unlink()
        except OSError:
            pass


def run_forever(path: Path, label: str) -> int:
    print(f"worker started: {label}", flush=True)
    print(f"stderr check: {label}", file=sys.stderr, flush=True)
    counter = 0
    try:
        while True:
            heartbeat(path, counter)
            counter += 1
            time.sleep(0.04)
    except KeyboardInterrupt:
        return 0


def main() -> int:
    mode = sys.argv[1] if len(sys.argv) > 1 else "long"
    if mode == "fail":
        print("expected failure for test", file=sys.stderr, flush=True)
        return 7
    if mode == "once":
        print("one-shot completed", flush=True)
        return 0
    if mode == "tree":
        parent_path = Path(sys.argv[2] if len(sys.argv) > 2 else "parent.txt").resolve()
        child_path = Path(sys.argv[3] if len(sys.argv) > 3 else "child.txt").resolve()
        child = subprocess.Popen(
            [sys.executable, str(Path(__file__).resolve()), "long", str(child_path), "child"],
            stdout=subprocess.DEVNULL,
            stderr=subprocess.DEVNULL,
        )
        try:
            return run_forever(parent_path, f"parent->{child.pid}")
        finally:
            if child.poll() is None:
                child.terminate()
            try:
                child.wait(timeout=2)
            except Exception:
                child.kill()
    path = Path(sys.argv[2] if len(sys.argv) > 2 else "heartbeat.txt").resolve()
    label = sys.argv[3] if len(sys.argv) > 3 else mode
    return run_forever(path, label)


if __name__ == "__main__":
    raise SystemExit(main())
