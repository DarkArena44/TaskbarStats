#!/bin/bash
# Builds version 1.0.0 in the folder "old", for the update tests: it asks tests/server.py instead of GitHub.
# Arguments: the build script, and its arguments.
set -euo pipefail
rm -rf old; mkdir old
git archive HEAD | tar -x -C old
cd old
sed -i.bak 's:<Version>.*</Version>:<Version>1.0.0</Version>:' Directory.Build.props
script=$1; shift
"./$script" ${1:+"$1"} -p:DefineConstants=TEST_UPDATE
