#!/usr/bin/env bash
# Prints tag=YY.MM.N (N restarts every month) and version=Y.M.N for MSBuild.
set -euo pipefail
month=$(date -u -d '+7 hours' +%y.%m) # Vietnam time; runners use UTC
last=$(git tag --list "$month.*" | sed -n "s/^${month%.*}\.${month#*.}\.\([0-9][0-9]*\)$/\1/p" | sort -n | tail -n 1)
build=$(( ${last:-0} + 1 ))
echo "tag=$month.$build"
echo "version=$((10#${month%.*})).$((10#${month#*.})).$build"
