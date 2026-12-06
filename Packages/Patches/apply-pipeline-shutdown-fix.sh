#!/bin/sh
set -eu

patch_dir=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)
project=$(CDPATH='' cd -- "$patch_dir/../.." && pwd)
patch_file="$patch_dir/com.unity.pipeline-1.0.0-shutdown-response.patch"
embedded_package="$project/Packages/com.unity.pipeline"
cached_package=''
for candidate in "$project"/Library/PackageCache/com.unity.pipeline@*; do
    if [ -f "$candidate/package.json" ]; then
        cached_package="$candidate"
        break
    fi
done

if [ -e "$embedded_package" ]; then
    if patch --dry-run -R -F 0 -p1 -s -d "$embedded_package" -i "$patch_file" </dev/null; then
        echo 'Unity Pipeline shutdown fix is already installed.'
        exit 0
    fi
    echo 'An existing embedded Unity Pipeline package would be overwritten. Leaving it in place.' >&2
    exit 1
fi

if [ ! -f "$cached_package/package.json" ]; then
    echo 'Resolve com.unity.pipeline 1.0.0 in Unity before applying this patch.' >&2
    exit 1
fi

mkdir -p "$project/Temp"
stage=$(mktemp -d "$project/Temp/pipeline-patch.XXXXXX")
trap 'rm -rf -- "$stage"' EXIT
cp -R "$cached_package" "$stage/com.unity.pipeline"
staged_package="$stage/com.unity.pipeline"

if ! patch --dry-run -R -F 0 -p1 -s -d "$staged_package" -i "$patch_file" </dev/null; then
    patch -F 0 -p1 -s -d "$staged_package" -i "$patch_file" </dev/null
fi

mv "$staged_package" "$embedded_package"
echo 'Unity Pipeline shutdown fix installed as an embedded package.'
