"""Command line interface for fosswin."""

from __future__ import annotations

import argparse
import sys

from . import __version__, core
from .errors import FosswinError


def build_parser() -> argparse.ArgumentParser:
    p = argparse.ArgumentParser(
        prog="fosswin",
        description="Install open-source software from official GitHub releases on "
                    "Windows - free alternatives to paid apps. Downloads are verified "
                    "with SHA-256 before anything is executed.")
    p.add_argument("--version", action="version", version=f"fosswin {__version__}")
    p.add_argument("--catalog", action="append", default=[], metavar="DIR",
                   help="extra catalog directory (repeatable; overrides the built-in catalog)")
    p.add_argument("--arch", choices=["x64", "arm64", "x86", "any"], default="x64",
                   help="CPU architecture to install (default: x64)")
    p.add_argument("-y", "--yes", action="store_true", help="do not ask for confirmation")
    p.add_argument("--dry-run", action="store_true", help="show what would happen without changing anything")
    p.add_argument("--allow-unverified", action="store_true",
                   help="allow installing an asset that has no published SHA-256 (not recommended)")
    p.add_argument("-v", "--verbose", action="store_true", help="verbose output")
    p.add_argument("--quiet-progress", action="store_true", help="hide the download progress bar")

    sub = p.add_subparsers(dest="command", required=True)
    sub.add_parser("list", help="list all packages in the catalog")
    sp = sub.add_parser("search", help="search the catalog (also matches paid apps being replaced)")
    sp.add_argument("query")
    ip = sub.add_parser("info", help="show details about a package")
    ip.add_argument("id")
    inst = sub.add_parser("install", help="download, verify and install package(s)")
    inst.add_argument("ids", nargs="+")
    un = sub.add_parser("uninstall", help="uninstall package(s)")
    un.add_argument("ids", nargs="+")
    up = sub.add_parser("update", help="update installed packages to their latest GitHub release")
    up.add_argument("ids", nargs="*")
    sub.add_parser("installed", help="list installed packages")
    sub.add_parser("doctor", help="show environment and catalog health")
    st = sub.add_parser("store", help="launch the fosswin store web UI (Microsoft Store-style, loopback only)")
    st.add_argument("--host", default="127.0.0.1", help="bind host (default: 127.0.0.1)")
    st.add_argument("--port", type=int, default=8734, help="bind port (default: 8734)")
    st.add_argument("--no-browser", action="store_true", help="do not open the browser automatically")
    st.add_argument("--allow-public", action="store_true",
                    help="allow binding a non-loopback host (not recommended)")
    return p


def main(argv: list | None = None) -> int:
    args = build_parser().parse_args(argv)
    opts = core.Options(
        yes=args.yes,
        dry_run=args.dry_run,
        allow_unverified=args.allow_unverified,
        arch=args.arch,
        extra_catalogs=args.catalog,
        verbose=args.verbose,
        quiet_progress=args.quiet_progress,
    )
    try:
        if args.command == "list":
            return core.cmd_list(opts)
        if args.command == "search":
            return core.cmd_search(args.query, opts)
        if args.command == "info":
            return core.cmd_info(args.id, opts)
        if args.command == "install":
            return core.cmd_install(args.ids, opts)
        if args.command == "uninstall":
            return core.cmd_uninstall(args.ids, opts)
        if args.command == "update":
            return core.cmd_update(args.ids or None, opts)
        if args.command == "installed":
            return core.cmd_installed(opts)
        if args.command == "doctor":
            return core.cmd_doctor(opts)
        if args.command == "store":
            from .store.server import serve
            serve(host=args.host, port=args.port, opts=opts,
                  open_browser=not args.no_browser, allow_public=args.allow_public)
            return 0
    except FosswinError as exc:
        print(f"error: {exc}", file=sys.stderr)
        return 1
    except KeyboardInterrupt:
        print("\naborted.", file=sys.stderr)
        return 130
    return 2
