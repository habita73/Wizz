#!/usr/bin/env python3
"""أداة محلية قابلة للتكرار لمحاكاة «الخادم حفظ والرد لم يصل».

تعترض الأداة الاتصال بين المتصفح والخدمة المحلية على مستوى TCP، وتمرّر كل ما
يرسله المتصفح إلى الخادم، ثم تُسقط بايتات الرد فقط على الاتصال الذي أرسل طلباً
بعد تفعيل الإشارة. أي أن الطلب يصل ويُنفَّذ، لكن المتصفح لا يرى نتيجته.

في Blazor Server يُستهدف اتصال WebSocket `/_blazor?id=...` فقط؛ ردود طلبات
التفاوض `/_blazor/negotiate` لا تُسقط لأن إسقاطها يمنع إنشاء الدائرة أصلًا.

قيود صارمة:
  - loopback فقط: ترفض الأداة أي عنوان غير 127.0.0.1 / localhost / ::1.
  - لا اتصال خارجي، لا VPS، لا مفاتيح SSH، لا نطاق خارجي.
  - لا تلمس قاعدة البيانات ولا أي ملف من ملفات التطبيق.
  - تعمل بالإشارة: arm يُفعّل الإسقاط، disarm يُلغيه، status يعرض الحالة.
  - --one-shot يُلغي الإشارة تلقائياً بعد أول رد يُسقط، لتجنّب انقطاع طويل.
  - --match-out (اختياري) يقيد الإسقاط بقطعة رد تحتوي كل العلامات المذكورة؛
    يُفيد عندما يقطع إسقاطُ أولِ ردٍ نداءَ JavaScript ينتظره الخادم قبل الحفظ.
  - --no-compress يزيل عرض الضغط من مصافحة WebSocket حتى تبقى الرسائل مقروءة؛
    لازم قبل استخدام --match-out لأن Blazor يضغط الإطارات بـ permessage-deflate.

تنبيه: إسقاط أول رد بعد الضغطة قد يُلغي نداء JavaScript قبل اكتمال الحفظ؛
راقب قاعدة البيانات بعد كل محاولة ولا تستنتج النتيجة من رسالة المتصفح وحدها.

مثال — الأمر الذي حقّق الحالة النظيفة وتكرّر بنجاح في 2026-12-18:
  python tools/wizz_lost_response_proxy.py serve --listen-port 5184 \
      --target-port 5183 --flag C:/Users/habit/AppData/Local/Temp/opencode/wizz-drop.flag \
      --log C:/Users/habit/AppData/Local/Temp/opencode/wizz-lost-response.log \
      --one-shot --no-compress \
      --match-out "localStorage.removeItem" --match-out "wizz.sale.operation.v1" --trace

  python tools/wizz_lost_response_proxy.py arm   --flag <PATH>
  python tools/wizz_lost_response_proxy.py status --flag <PATH>
  python tools/wizz_lost_response_proxy.py disarm --flag <PATH>
"""

from __future__ import annotations

import argparse
import socket
import sys
import threading
import time
from datetime import datetime
from pathlib import Path

LOOPBACK = {"127.0.0.1", "localhost", "::1", "127.1"}


def loopback_host(value: str) -> str:
    if value not in LOOPBACK:
        raise ValueError(f"refusing non-loopback address: {value!r}")
    return "127.0.0.1" if value in {"localhost", "127.1"} else value


class Logger:
    def __init__(self, path: Path | None):
        self.path = path
        self.lock = threading.Lock()
        if path is not None:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text("", encoding="utf-8")

    def log(self, text: str) -> None:
        line = f"{datetime.now().isoformat(timespec='seconds')} {text}\n"
        with self.lock:
            if self.path is None:
                sys.stdout.write(line)
                sys.stdout.flush()
            else:
                with self.path.open("a", encoding="utf-8") as fh:
                    fh.write(line)


class DropController:
    def __init__(self, flag: Path, one_shot: bool, logger: Logger, window: float,
                 match_out: list[str], trace: bool, no_compress: bool):
        self.flag = flag
        self.one_shot = one_shot
        self.logger = logger
        self.window = window
        self.match_out = match_out
        self.trace = trace
        self.no_compress = no_compress
        self.lock = threading.Lock()
        self.dropped = 0

    def armed(self) -> bool:
        return self.flag.exists()

    def disarm(self) -> None:
        try:
            self.flag.unlink()
            self.logger.log(f"DISARM flag={self.flag}")
        except FileNotFoundError:
            pass

    def should_drop(self, client_activity: float | None, chunk: bytes) -> bool:
        if client_activity is None or not self.armed():
            return False
        if time.monotonic() - client_activity > self.window:
            return False
        # استهدف ردًا محددًا: كل العلامات يجب أن توجد في نفس القطعة. هذا يمنع
        # إسقاط نداءات JavaScript التي ينتظرها الخادم قبل الحفظ، ويجعل الإسقاط
        # بعد الحفظ فقط (مثل مسح مفتاح العملية من المتصفح).
        if any(m.encode("utf-8") not in chunk for m in self.match_out):
            return False
        with self.lock:
            if self.one_shot and self.dropped > 0:
                return False
            self.dropped += 1
            count = self.dropped
        self.logger.log(
            f"DROP #{count} bytes of server response (client request was forwarded) "
            f"match={self.match_out} chunk={chunk[:240].decode('utf-8', 'replace')!r}"
        )
        if self.one_shot:
            self.disarm()
        return True


def pump(source: socket.socket, dest: socket.socket, controller: DropController,
         to_server: bool, logger: Logger, state: dict) -> None:
    """Copy bytes one way. On the server->client path, drop while armed."""
    try:
        while True:
            chunk = source.recv(65536)
            if not chunk:
                break
            if to_server:
                # Any client data while the flag is armed marks this connection
                # as the one carrying the request whose response must be lost.
                if controller.armed():
                    state["client_activity"] = time.monotonic()
                if state["first_line"] is None and b"\n" in chunk:
                    state["first_line"] = chunk.split(b"\n", 1)[0][:160].decode("ascii", "replace")
                    # Blazor Server: ضغطة الزر تسري عبر اتصال WebSocket /_blazor?id=...
                    # أما POST /_blazor/negotiate فهو تفاوض إعادة اتصال، وإسقاط رده
                    # يمنع إنشاء الدائرة أصلًا فيمنع البيع — وهذا ما حدث في المحاولة الأولى.
                    state["eligible_ws"] = state["first_line"].startswith("GET /_blazor?id=")
                    if state["eligible_ws"] and controller.no_compress \
                            and not state.get("handshake_rewritten") \
                            and b"Sec-WebSocket-Extensions:" in chunk:
                        kept = [
                            line for line in chunk.split(b"\r\n")
                            if not line.lower().startswith(b"sec-websocket-extensions:")
                        ]
                        chunk = b"\r\n".join(kept)
                        state["handshake_rewritten"] = True
                        logger.log("HANDSHAKE removed Sec-WebSocket-Extensions (no compression)")
                logger.log(f"FWD client->server {len(chunk)} bytes {state['first_line'] or ''}".rstrip())
                dest.sendall(chunk)
            else:
                if state.get("eligible_ws") and controller.trace:
                    logger.log(
                        f"TRACE server->client {len(chunk)} bytes: "
                        f"{chunk[:400].decode('utf-8', 'replace')!r}"
                    )
                if state.get("eligible_ws") and controller.should_drop(state["client_activity"], chunk):
                    continue
                dest.sendall(chunk)
    except OSError as exc:
        logger.log(f"SOCKET {exc}")
    finally:
        try:
            dest.shutdown(socket.SHUT_WR)
        except OSError:
            pass


def handle(client: socket.socket, target: tuple[str, int], controller: DropController,
           logger: Logger) -> None:
    logger.log(f"CONNECT from {client.getpeername()}")
    state: dict = {"client_activity": None, "first_line": None}
    try:
        with socket.create_connection(target, timeout=10) as upstream:
            # مهلة create_connection تُورَّث للسوكيت، فتُغلق WebSocket كل ١٠ ثوانٍ
            # وتُجبر Blazor على إعادة التفاوض باستمرار. الاتصال المنشأ يبقى بلا مهلة.
            upstream.settimeout(None)
            t_in = threading.Thread(
                target=pump, args=(client, upstream, controller, True, logger, state), daemon=True
            )
            t_out = threading.Thread(
                target=pump, args=(upstream, client, controller, False, logger, state), daemon=True
            )
            t_in.start()
            t_out.start()
            t_in.join()
            t_out.join()
    except OSError as exc:
        logger.log(f"CONNECT FAILED {exc}")
    finally:
        client.close()
        logger.log("CLOSE")


def cmd_serve(args: argparse.Namespace) -> int:
    listen_host = loopback_host(args.listen_host)
    target = (loopback_host(args.target_host), args.target_port)
    flag = Path(args.flag).expanduser()
    logger = Logger(Path(args.log).expanduser() if args.log else None)
    controller = DropController(flag, args.one_shot, logger, args.window,
                                list(args.match_out), args.trace, args.no_compress)
    logger.log(f"START listen={listen_host}:{args.listen_port} target={target[0]}:{target[1]} "
               f"flag={flag} one_shot={args.one_shot} window={args.window}s "
               f"match_out={args.match_out} trace={args.trace} no_compress={args.no_compress}")

    server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    server.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
    server.bind((listen_host, args.listen_port))
    server.listen(64)
    try:
        while True:
            client, _ = server.accept()
            threading.Thread(
                target=handle, args=(client, target, controller, logger), daemon=True
            ).start()
    except KeyboardInterrupt:
        logger.log("STOP (keyboard interrupt)")
    finally:
        server.close()
    return 0


def cmd_arm(args: argparse.Namespace) -> int:
    flag = Path(args.flag).expanduser()
    flag.parent.mkdir(parents=True, exist_ok=True)
    flag.write_text(datetime.now().isoformat(timespec="seconds"), encoding="utf-8")
    print(f"ARMED {flag}")
    return 0


def cmd_disarm(args: argparse.Namespace) -> int:
    flag = Path(args.flag).expanduser()
    try:
        flag.unlink()
        print(f"DISARMED {flag}")
    except FileNotFoundError:
        print(f"ALREADY DISARMED {flag}")
    return 0


def cmd_status(args: argparse.Namespace) -> int:
    flag = Path(args.flag).expanduser()
    state = "ARMED" if flag.exists() else "not armed"
    print(f"{state} {flag}")
    return 0


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)

    p = sub.add_parser("serve", help="run the loopback proxy")
    p.add_argument("--listen-host", default="127.0.0.1")
    p.add_argument("--listen-port", type=int, default=5184)
    p.add_argument("--target-host", default="127.0.0.1")
    p.add_argument("--target-port", type=int, default=5183)
    p.add_argument("--flag", required=True)
    p.add_argument("--log")
    p.add_argument("--one-shot", action="store_true", help="disarm after the first dropped response")
    p.add_argument("--window", type=float, default=60.0,
                   help="only drop on a connection with client activity in the last N seconds")
    p.add_argument("--match-out", action="append", default=[],
                   help="only drop a response chunk containing ALL these UTF-8 strings "
                        "(repeatable); empty means drop the first eligible chunk")
    p.add_argument("--trace", action="store_true",
                   help="log the first bytes of every server response on the WebSocket")
    p.add_argument("--no-compress", action="store_true",
                   help="strip Sec-WebSocket-Extensions from the handshake so response "
                        "frames stay readable and --match-out can inspect them")
    p.set_defaults(func=cmd_serve)

    for name, fn, help_text in (
        ("arm", cmd_arm, "arm response dropping"),
        ("disarm", cmd_disarm, "disarm response dropping"),
        ("status", cmd_status, "show flag state"),
    ):
        sp = sub.add_parser(name, help=help_text)
        sp.add_argument("--flag", required=True)
        sp.set_defaults(func=fn)

    args = parser.parse_args()
    try:
        return int(args.func(args))
    except ValueError as exc:
        print(f"REFUSED: {exc}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
