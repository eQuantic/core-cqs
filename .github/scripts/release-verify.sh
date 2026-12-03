#!/usr/bin/env bash
# semantic-release verifyConditions step: refuse to start a release without the NuGet key,
# BEFORE anything is analyzed, tagged, committed or published.
set -euo pipefail

if [ -z "${NUGET_KEY:-}" ]; then
  {
    echo "NUGET_KEY is empty: releases are disarmed."
    echo "The key comes from the 'Log in to nuget.org' step (Trusted Publishing). nuget.org needs a"
    echo "policy naming the owner eQuantic, the repository core-cqs, the workflow release.yml and the"
    echo "environment nuget, and the NUGET_USER secret names the account that owns it."
  } >&2
  exit 1
fi
