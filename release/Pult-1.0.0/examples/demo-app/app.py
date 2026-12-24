"""Мини-программа для знакомства с панелью «Пульт».

Запускается только стандартной библиотекой Python:
    python app.py
Веб-интерфейс: http://127.0.0.1:5057/
"""

from __future__ import annotations

import sys
from datetime import datetime
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer


if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")


PAGE = """<!doctype html>
<html lang="ru">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <title>Демо-витрина · Пульт</title>
  <style>
    :root { color-scheme: light; --ink:#172033; --muted:#667085; --accent:#4f46e5; --bg:#f5f6fa; }
    * { box-sizing: border-box; }
    body { margin:0; min-height:100vh; display:grid; place-items:center; padding:32px;
           font-family:"Segoe UI",system-ui,sans-serif; color:var(--ink); background:
           radial-gradient(circle at 15% 10%,#e8e9ff 0,transparent 34%),
           radial-gradient(circle at 90% 85%,#d7f7eb 0,transparent 30%),var(--bg); }
    main { width:min(720px,100%); background:#fff; border:1px solid #e1e6ef; border-radius:26px;
           padding:44px; box-shadow:0 18px 50px rgba(23,32,51,.10); }
    .badge { display:inline-flex; align-items:center; gap:8px; background:#e7f7f1; color:#087a5d;
             font-weight:600; font-size:14px; border-radius:999px; padding:8px 14px; }
    .dot { width:8px; height:8px; border-radius:50%; background:#0e9f76; }
    h1 { font-size:38px; letter-spacing:-1px; margin:22px 0 12px; line-height:1.1; }
    p { font-size:18px; line-height:1.55; color:var(--muted); margin:0 0 28px; }
    .grid { display:grid; grid-template-columns:repeat(3,1fr); gap:12px; margin:26px 0; }
    .tile { border:1px solid #edf0f5; border-radius:16px; padding:16px; background:#fafbfe; }
    .tile b { display:block; font-size:20px; margin-bottom:4px; }
    .tile span { color:var(--muted); font-size:13px; }
    footer { border-top:1px solid #edf0f5; margin-top:28px; padding-top:20px; color:var(--muted); font-size:14px; }
    code { background:#f1f3f8; padding:3px 7px; border-radius:6px; color:#364152; }
  </style>
</head>
<body>
  <main>
    <div class="badge"><span class="dot"></span>Программа работает</div>
    <h1>Демо-витрина запущена</h1>
    <p>Это локальный веб-интерфейс небольшой программы. Панель «Пульт» не меняет её код —
       только запускает процесс и открывает этот адрес одной кнопкой.</p>
    <div class="grid">
      <div class="tile"><b>5057</b><span>локальный порт</span></div>
      <div class="tile"><b>127.0.0.1</b><span>только этот компьютер</span></div>
      <div class="tile"><b id="clock">—</b><span>время сервера</span></div>
    </div>
    <footer>Попробуйте нажать «Остановить» в панели — сервер завершится, а эта страница перестанет открываться.
      Для повторного запуска нажмите «Запустить». Закрытие панели работу сервера не остановит.</footer>
  </main>
  <script>
    function tick() {
      const now = new Date();
      document.getElementById('clock').textContent =
        now.toLocaleTimeString('ru-RU', {hour:'2-digit', minute:'2-digit', second:'2-digit'});
    }
    tick(); setInterval(tick, 1000);
  </script>
</body>
</html>
"""


class Handler(BaseHTTPRequestHandler):
    server_version = "PultDemo/1.0"

    def do_GET(self) -> None:
        if self.path in ("/", "/index.html"):
            body = PAGE.encode("utf-8")
            self.send_response(200)
            self.send_header("Content-Type", "text/html; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)
            return
        if self.path == "/healthz":
            body = b"ok\n"
            self.send_response(200)
            self.send_header("Content-Type", "text/plain; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            return
        self.send_error(404, "Not Found")

    def log_message(self, fmt: str, *args: object) -> None:
        stamp = datetime.now().strftime("%H:%M:%S")
        print(f"[{stamp}] {self.address_string()} {fmt % args}", flush=True)


def main() -> int:
    port = 5057
    if len(sys.argv) > 1:
        try:
            port = int(sys.argv[1])
        except ValueError:
            print(f"Некорректный порт: {sys.argv[1]}", file=sys.stderr)
            return 2
    server = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    print(f"Демо-витрина запущена: http://127.0.0.1:{port}/", flush=True)
    print("Остановить сервер можно кнопкой «Остановить» в панели или клавишами Ctrl+C.", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("Остановлено пользователем.", flush=True)
    finally:
        server.server_close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
