"""Тестовый TCP-сервер: слушает заданный адрес и порт до принудительной остановки."""

from __future__ import annotations

import socket
import sys
import time


def main() -> int:
    host = sys.argv[1] if len(sys.argv) > 1 else "127.0.0.1"
    port = int(sys.argv[2]) if len(sys.argv) > 2 else 0
    family = socket.AF_INET6 if ":" in host else socket.AF_INET
    server = socket.socket(family, socket.SOCK_STREAM)
    try:
        server.bind((host, port))
        server.listen(16)
        print(f"listener ready: {host}:{server.getsockname()[1]}", flush=True)
        while True:
            time.sleep(0.2)
    finally:
        server.close()


if __name__ == "__main__":
    raise SystemExit(main())
