#!/usr/bin/env bash
set -euo pipefail

task_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
task_mode="--compile-only"
task_team=""
task_export_options=""
task_allow_updates=0

usage() {
    cat <<'USAGE'
Usage: bash Tools/build-macos.sh [--compile-only | --archive] [--team TEAMID]
       [--export-options /absolute/path/ExportOptions.plist] [--allow-provisioning-updates]

--compile-only builds unsigned for a generic iOS device with Xcode27+.
--archive builds a signed device archive using an already configured Apple team.
Export is optional and requires caller-supplied Xcode ExportOptions.plist.
No account setup, signing secrets or cloud upload is performed by this script.
USAGE
}

while [[ $# -gt 0 ]]; do
    case "$1" in
        --compile-only|--archive) task_mode="$1"; shift ;;
        --team) [[ $# -ge 2 ]] || { usage >&2; exit 2; }; task_team="$2"; shift 2 ;;
        --export-options) [[ $# -ge 2 ]] || { usage >&2; exit 2; }; task_export_options="$2"; shift 2 ;;
        --allow-provisioning-updates) task_allow_updates=1; shift ;;
        --help|-h) usage; exit 0 ;;
        *) usage >&2; exit 2 ;;
    esac
done

[[ "$(uname -s)" == Darwin ]] || { echo "A macOS host with Xcode27+ is required; no build was attempted." >&2; exit 2; }
command -v xcodebuild >/dev/null || { echo "Select a full Xcode27+ installation first." >&2; exit 2; }
task_sdk=iphoneos
task_sdk_version="$(xcrun --sdk "$task_sdk" --show-sdk-version)"
task_sdk_major="${task_sdk_version%%.*}"
[[ "$task_sdk_major" =~ ^[0-9]+$ ]] && ((task_sdk_major >= 27)) || {
    echo "The selected SDK is $task_sdk_version; this prototype needs iOS27 SDK APIs." >&2; exit 2;
}

task_output="${RTMN_IOS_BUILD_DIR:-"$task_root/BuildArtifacts"}"
mkdir -p -- "$task_output"
task_args=(-project "$task_root/CaptureProbe.xcodeproj" -scheme CaptureProbe -derivedDataPath "$task_output/DerivedData")

if [[ "$task_mode" == --compile-only ]]; then
    xcodebuild "${task_args[@]}" -configuration Debug -destination 'generic/platform=iOS' \
        CODE_SIGNING_ALLOWED=NO CODE_SIGNING_REQUIRED=NO build 2>&1 | tee "$task_output/compile.log"
    echo "Unsigned iOS compilation passed. This is not a signed installable iPhone app or a capture test."
else
    [[ "$task_team" =~ ^[A-Z0-9]{10}$ ]] || { echo "--archive requires an existing ten-character Apple --team ID." >&2; exit 2; }
    task_archive="$task_output/CaptureProbe.xcarchive"
    task_sign_args=("DEVELOPMENT_TEAM=$task_team")
    [[ "$task_allow_updates" -eq 0 ]] || task_sign_args+=(-allowProvisioningUpdates)
    xcodebuild "${task_args[@]}" -configuration Release -destination 'generic/platform=iOS' \
        -archivePath "$task_archive" "${task_sign_args[@]}" archive 2>&1 | tee "$task_output/archive.log"
    if [[ -n "$task_export_options" ]]; then
        [[ "$task_export_options" == /* && -f "$task_export_options" ]] || {
            echo "Export options must name an existing absolute-path plist." >&2; exit 2;
        }
        xcodebuild -exportArchive -archivePath "$task_archive" -exportPath "$task_output/Export" \
            -exportOptionsPlist "$task_export_options" "${task_sign_args[@]}" 2>&1 | tee "$task_output/export.log"
    fi
    echo "Device archive created. Verify signing, entitlement and actual iPhone capture behavior before distribution."
fi
