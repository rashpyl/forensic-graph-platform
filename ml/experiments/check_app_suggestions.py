"""Check that the application's suggestions equal Adamic–Adar on G-co-offend from ``fgml``.

The application computes the suggestions in C# (``LinkSuggestionScorer``); this script
asks a running API for the suggestions of a random sample of persons and compares them
with the Python implementation used in the experiments:

* every suggested person is a candidate in Python and has the same score (±1e-4);
* no Python candidate with a higher score than the last suggestion is missing.

It also reports the response times. Usage (the API must run against the same database)::

    python -m experiments.check_app_suggestions --database fg_bench_10k \\
        --api http://localhost:5199 --user analyst@forensic.local --password ...
"""

from __future__ import annotations

import argparse
import http.cookiejar
import json
import random
import statistics
import time
import urllib.request

from fgml import graphs, scores
from fgml.data import synthetic

LIMIT = 50
TOLERANCE = 1e-4


class Api:
    def __init__(self, base: str) -> None:
        self.base = base.rstrip("/")
        self.jar = http.cookiejar.CookieJar()
        self.opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(self.jar))
        self.token = ""

    def request(self, method: str, path: str, body: object | None = None) -> object:
        data = None if body is None else json.dumps(body).encode()
        req = urllib.request.Request(self.base + path, data=data, method=method)
        req.add_header("Content-Type", "application/json")
        if self.token:
            req.add_header("X-XSRF-TOKEN", self.token)
        with self.opener.open(req) as response:
            raw = response.read()
        return json.loads(raw) if raw else None

    def sign_in(self, user: str, password: str) -> None:
        self.token = self.request("GET", "/api/auth/csrf")["token"]
        self.request("POST", "/api/auth/login", {"email": user, "password": password})
        self.token = self.request("GET", "/api/auth/csrf")["token"]


def python_scores(graph, person: str) -> dict[str, float]:
    """AA of every candidate of ``person`` by the rule of ``fgml.candidates``.

    Candidates: distance 2 or an unrecorded edge (offended together), minus recorded pairs.
    """
    recorded = {n for n in graph[person] if graph[person][n]["recorded"]}
    found = set()
    for w in graph[person]:
        found.update(graph[w])
    found.update(n for n in graph[person] if not graph[person][n]["recorded"])
    found -= recorded | {person}
    pairs = [synthetic.pair(person, c) for c in found]
    frame = scores.score(graph, pairs, {})
    return {
        (b if a == person else a): aa
        for a, b, aa in zip(frame["person_a"], frame["person_b"], frame["aa"], strict=True)
    }


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--database", default="fg_bench_10k")
    parser.add_argument("--api", default="http://localhost:5199")
    parser.add_argument("--user", default="analyst@forensic.local")
    parser.add_argument("--password", required=True)
    parser.add_argument("--sample", type=int, default=200)
    parser.add_argument("--seed", type=int, default=7)
    args = parser.parse_args()

    dataset = synthetic.load(args.database)
    graph = graphs.build(dataset, graphs.Variant.CO_OFFEND)
    with_edges = sorted(n for n in graph if graph.degree(n) > 0)
    sample = random.Random(args.seed).sample(with_edges, min(args.sample, len(with_edges)))

    api = Api(args.api)
    api.sign_in(args.user, args.password)

    mismatches = 0
    times = []
    suggested = 0
    for person in sample:
        start = time.perf_counter()
        rows = api.request("GET", f"/api/persons/{person}/suggestions?limit={LIMIT}")
        times.append((time.perf_counter() - start) * 1000)
        expected = python_scores(graph, person)
        suggested += len(rows)

        for row in rows:
            other = row["personId"]
            if other not in expected or abs(expected[other] - row["score"]) > TOLERANCE:
                mismatches += 1
                print(f"score mismatch {person} -> {other}: api {row['score']}, python {expected.get(other)}")

        if len(rows) == LIMIT:
            floor = min(r["score"] for r in rows)
            missing = {c for c, s in expected.items() if s > floor + TOLERANCE} - {r["personId"] for r in rows}
        else:
            missing = set(expected) - {r["personId"] for r in rows}
        if missing:
            mismatches += 1
            print(f"missing for {person}: {sorted(missing)[:5]}")

    print(f"persons checked: {len(sample)}, suggestions compared: {suggested}, mismatches: {mismatches}")
    print(
        f"response time ms: median {statistics.median(times):.1f}, "
        f"p95 {statistics.quantiles(times, n=20)[-1]:.1f}, max {max(times):.1f}"
    )


if __name__ == "__main__":
    main()
