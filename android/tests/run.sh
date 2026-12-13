#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")/.."
classes=$(mktemp -d)
trap 'rm -rf "$classes"' EXIT
javac -d "$classes" app/src/main/java/com/example/secondmonitor/StreamState.java tests/StreamStateTest.java
java -cp "$classes" com.example.secondmonitor.StreamStateTest
