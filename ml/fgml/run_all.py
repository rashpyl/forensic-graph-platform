"""All batch jobs of the application, one after the other: event links, then forecasts.

    python -m fgml.run_all --database forensic [--as-of 2026-02-27]

``--as-of`` applies to the forecast only (:mod:`fgml.forecast.job`). A job without enough
recorded links to learn from stores nothing; the other one still runs. The exit code is 0
when both stored their results.
"""

from __future__ import annotations

import argparse
import os
import sys

from fgml.data.synthetic import DEFAULT_DSN
from fgml.events import suggest
from fgml.forecast import job


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--database", required=True)
    parser.add_argument("--dsn", default=os.environ.get("FG_ML_DSN", DEFAULT_DSN), help="connection without dbname")
    parser.add_argument("--as-of", default=None, help="forecast from this date or time (default: the latest event)")
    args = parser.parse_args()
    failed = False
    for work in (lambda: suggest.run(args.database, args.dsn), lambda: job.run(args.database, args.dsn, args.as_of or None)):
        try:
            print(work(), flush=True)
        except ValueError as e:
            print(e, file=sys.stderr, flush=True)
            failed = True
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
