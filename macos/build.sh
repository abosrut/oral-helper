#!/usr/bin/env bash
# Homebrew whisper.cpp 1.9.x + ggml 1.x on macOS 26 / Apple Silicon.
set -eu
cd "$(dirname "$0")"
test "$(uname -m)" = arm64
D="${WHISPER_PREFIX:-$(brew --prefix whisper.cpp)}"
G="${GGML_PREFIX:-$(brew --prefix ggml)}"
app="../dist/Устный помощник.app"
c="$app/Contents"
L="$c/Frameworks"
mkdir -p "$L" "$c/MacOS" "$c/Resources" build/cache
model="${WHISPER_MODEL:-build/ggml-small.bin}"
if [[ ! -f "$model" ]]; then
  curl -fL --retry 3 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin' -o "$model.part"
  mv "$model.part" "$model"
fi
echo "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b  $model" | shasum -a 256 -c -
cp src/Info.plist "$c/"
cp Helper.icns *-LICENSE "$c/Resources/"
cp "$model" "$c/Resources/ggml-small.bin"
cp -L "$D/lib/libwhisper.1.dylib" "$G/lib/libggml.1.dylib" "$G/lib/libggml-base.1.dylib" "$G"/libexec/libggml-{blas,cpu-apple_*,metal}.so "$L/"
chmod u+w "$L"/*
for f in "$L"/*; do
  if [[ "$f" = *.dylib ]];then install_name_tool -id "@rpath/$(basename "$f")" "$f";fi
  otool -L "$f" | awk 'NR>1 && $1 ~ /libggml(-base)?\.1\.dylib$/ {print $1}' | while IFS= read -r dep;do
    if [[ "$dep" != @rpath/* ]];then install_name_tool -change "$dep" "@rpath/$(basename "$dep")" "$f";fi
  done
  codesign -fs - "$f"
done
clang -O3 -I"$D/include" -I"$G/include" -c src/Bridge.c -o build/bridge.o
swiftc -swift-version 5 -target arm64-apple-macos26.0 -module-cache-path build/cache -import-objc-header src/Bridge.h src/*.swift build/bridge.o -L"$L" -lwhisper.1 -lggml.1 -lggml-base.1 -Xlinker -rpath -Xlinker @executable_path/../Frameworks -o "$c/MacOS/OralHelper"
for pass in 1 2 3;do
  xattr -cr "$app"
  if codesign --force --sign - --identifier local.mishana.OralHelper "$app";then break;fi
done
codesign --verify --deep --verbose "$app"
