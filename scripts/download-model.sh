#!/usr/bin/env bash
# Downloads intfloat/multilingual-e5-small (ONNX export) into models/multilingual-e5-small.
# Usage (from the repository root):  ./scripts/download-model.sh [target-dir]
set -euo pipefail

base="https://huggingface.co/intfloat/multilingual-e5-small/resolve/main/onnx"
target="${1:-$(dirname "$0")/../models/multilingual-e5-small}"
mkdir -p "$target"

for file in sentencepiece.bpe.model model.onnx; do
  if [[ -f "$target/$file" ]]; then
    echo "$file already present, skipping."
    continue
  fi
  echo "Downloading $file ..."
  curl --fail --location --progress-bar --output "$target/$file.part" "$base/$file"
  mv "$target/$file.part" "$target/$file"
done

echo "Model ready in $target"
