#!/usr/bin/env python3
"""Stands in for TypeSafe's Jev on this computer, to try the game without a key.

    python3 Tools/fake_jev.py [--port 47630] [--delay 150] [--status 200] [--garbage] [--unsure]
    TYPESAFE_BASE_URL=http://127.0.0.1:47630 <the game or the bench>

It speaks POST /v1/systemone and picks the option that shares most wording with the state. That is enough to
see the fast half work, and says nothing about how well Jev judges.
"""
import argparse
import json
import re
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

options = argparse.ArgumentParser()
options.add_argument("--port", type=int, default=47630)
options.add_argument("--delay", type=int, default=150, help="milliseconds before an answer")
options.add_argument("--status", type=int, default=200, help="refuse everything with this HTTP status")
options.add_argument("--garbage", action="store_true", help="answer with something that is not JSON")
options.add_argument("--unsure", action="store_true", help="spread the probability evenly")
options = options.parse_args()


def words(value):
    return [w for part in value.values() for w in re.split("[，；]", part)] if isinstance(value, dict) else [str(value)]


def answer(question, state):
    criteria = question["criteria"]
    score = {name: sum(len(w) for w in words(state) if len(w) > 1 and w in str(text)) for name, text in criteria.items()}
    first = next(iter(criteria))
    choice = max(score, key=score.get) if max(score.values()) > 0 else first
    rest = 1 / len(criteria) if options.unsure else 0.1 / max(1, len(criteria) - 1)
    chances = {name: rest if options.unsure or name != choice else 0.9 for name in criteria}
    return {"type": "choice", "choice": choice, "probabilities": chances, "confidence": 0 if options.unsure else 0.87}


class Handler(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def do_POST(self):
        request = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        time.sleep(options.delay / 1000)
        if self.path != "/v1/systemone":
            return self.reply(404, {"detail": "Not Found"})
        if options.status != 200:
            return self.reply(options.status, {"detail": "refused on purpose"})
        self.reply(200, {"model": request["model"], "answers": {n: answer(q, request["state"]) for n, q in request["questions"].items()}, "usage": {"input_tokens": 0, "output_tokens": 0}})

    def reply(self, status, body):
        data = b"<html>" if options.garbage else json.dumps(body, ensure_ascii=False).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def log_message(self, *_):
        pass


ThreadingHTTPServer(("127.0.0.1", options.port), Handler).serve_forever()
