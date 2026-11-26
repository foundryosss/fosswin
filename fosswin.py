#!/usr/bin/env python3
"""Launcher for fosswin. Run with: python fosswin.py <command> [options]"""

import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from fosswin.cli import main

if __name__ == "__main__":
    raise SystemExit(main())
