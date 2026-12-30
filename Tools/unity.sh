#!/bin/bash
# Run a GameBuilder method in batch mode: Tools/unity.sh BuildAll   (close the Editor first)
cd "$(dirname "$0")/.."
V=$(sed -n 's/^m_EditorVersion: //p' ProjectSettings/ProjectVersion.txt)
"/c/Program Files/Unity/Hub/Editor/$V/Editor/Unity.exe" -batchmode -quit -projectPath "$(pwd -W)" \
  -executeMethod Yol.EditorTools.GameBuilder.$1 -logFile "$(pwd -W)/Logs/$1.log"
code=$?
grep -E "error CS|^BUILDER|^[A-Za-z.]*Exception:|rror building|Aborting" "Logs/$1.log" | sort -u | head -30
echo "exit $code"; exit $code
