#!/bin/sh
# Checks REC-052 with the image proto-recorder:latest: the program answers, runs without root rights, and keeps its data
# when the container is replaced.
set -eu
cd "$(dirname "$0")/.."
name=proto-recorder-check
url=http://localhost:5019

start() {
  docker run -d --name $name -p 127.0.0.1:5019:5010 -v $name:/data proto-recorder:latest > /dev/null
  for _ in $(seq 30); do
    curl -fs $url/api/icd > /dev/null && return
    sleep 1
  done
  docker logs $name
  exit 1
}

clean() {
  docker rm -f $name > /dev/null 2>&1 || true
  docker volume rm $name > /dev/null 2>&1 || true
}

trap clean EXIT
clean
start
curl -fs $url/ | grep -q '<div id="root">'
test "$(docker exec $name id -u)" != 0
curl -fs -X PUT --data-binary @examples/town-bakery/baseline.binpb "$url/api/icd?name=Bakery&version=1.0.0" > /dev/null
docker rm -f $name > /dev/null
start
curl -fs $url/api/icd | grep -q '"name":"Bakery"'
echo "The image works."
