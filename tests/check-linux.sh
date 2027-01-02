#!/bin/sh
# Checks REC-053: the Linux package works in an empty container without a network, and keeps its data.
# Usage: tests/check-linux.sh <ProtoRecorder-linux-x64.tar.gz>
set -eu
package=$(realpath "$1")
cd "$(dirname "$0")/.."
work=$(mktemp -d)
name=proto-recorder-check-linux

clean() {
  docker rm -f $name > /dev/null 2>&1 || true
  rm -rf "$work"
}
trap clean EXIT
docker rm -f $name > /dev/null 2>&1 || true

ask() {
  docker run --rm --network container:$name -v "$PWD/examples/town-bakery:/icd:ro" buildpack-deps:noble-curl \
    curl -fsS --retry 30 --retry-delay 1 --retry-all-errors "$@"
}

start() {
  docker run -d --name $name --network none --user "$(id -u):$(id -g)" -e HOME=/work/home -v "$work:/work" \
    buildpack-deps:noble-curl /work/ProtoRecorder/ProtoRecorder --Browser false > /dev/null
}

tar -xzf "$package" -C "$work"
mkdir "$work/home"
start
ask http://localhost:5010/ | grep -q '<div id="root">' || { docker logs $name; exit 1; }
ask -X PUT --data-binary @/icd/baseline.binpb "http://localhost:5010/api/icd?name=Bakery&version=1.0.0" > /dev/null
docker rm -f $name > /dev/null
start
ask http://localhost:5010/api/icd | grep -q '"name":"Bakery"' || { docker logs $name; exit 1; }
echo "The Linux package works."
