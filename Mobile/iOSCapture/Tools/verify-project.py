#!/usr/bin/env python3
"""Structural project checks only. This does not compile Swift or validate capture APIs."""
import argparse
import json
from pathlib import Path
import plistlib
import re
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parent.parent
checks = []

def check(condition, name):
    if not condition:
        raise ValueError(name)
    checks.append(name)

def read_plist(relative):
    with (root / relative).open("rb") as stream:
        return plistlib.load(stream)

def parse_openstep(text):
    # The generated project uses ordinary OpenStep property-list values, no external parser.
    tokens = re.findall(r'//[^\n]*|/\*.*?\*/|"(?:\\.|[^"\\])*"|[{}()=;,]|[^\s{}()=;,]+', text, re.S)
    tokens = [token for token in tokens if not token.startswith(("//", "/*"))]
    cursor = 0
    def take():
        nonlocal cursor
        value = tokens[cursor]
        cursor += 1
        return value
    def expect(value):
        if take() != value:
            raise ValueError("Malformed project property list")
    def value():
        token = take()
        if token == "{":
            result = {}
            while tokens[cursor] != "}":
                key = take()
                if key.startswith('"'):
                    key = json.loads(key)
                expect("=")
                if key in result:
                    raise ValueError("Duplicate project key: " + key)
                result[key] = value()
                expect(";")
            expect("}")
            return result
        if token == "(":
            result = []
            while tokens[cursor] != ")":
                result.append(value())
                if tokens[cursor] == ",":
                    expect(",")
                elif tokens[cursor] != ")":
                    raise ValueError("Malformed project array")
            expect(")")
            return result
        return json.loads(token) if token.startswith('"') else token
    result = value()
    check(cursor == len(tokens), "OpenStep project parses completely")
    return result

project = parse_openstep((root / "CaptureProbe.xcodeproj/project.pbxproj").read_text(encoding="utf-8"))
objects = project["objects"]
check(project["rootObject"] in objects, "Project root reference resolves")
def references(value):
    if isinstance(value, dict):
        for item in value.values(): yield from references(item)
    elif isinstance(value, list):
        for item in value: yield from references(item)
    elif re.fullmatch(r"[A-F0-9]{24}", value or ""):
        yield value
check(all(reference in objects for reference in references(objects)), "Every PBX object reference resolves")
file_refs = [obj for obj in objects.values() if obj.get("isa") == "PBXFileReference"]
source_names = {obj["path"] for obj in file_refs if obj.get("lastKnownFileType") == "sourcecode.swift"}
actual_names = {path.name for path in (root / "CaptureProbe").glob("*.swift")}
check(source_names == actual_names and len(actual_names) == 5, "All five Swift files are in the project")
for obj in file_refs:
    if obj.get("sourceTree") == "<group>":
        check((root / "CaptureProbe" / obj["path"]).is_file(), "File exists: " + obj["path"])
scheme = ET.parse(root / "CaptureProbe.xcodeproj/xcshareddata/xcschemes/CaptureProbe.xcscheme")
check(all(ref.attrib["BlueprintIdentifier"] in objects for ref in scheme.findall(".//BuildableReference")), "Shared scheme targets resolve")
info = read_plist("CaptureProbe/Info.plist")
check(info["UIBackgroundModes"] == ["screen-capture"], "App-only screen capture background mode declared")
check("NSMicrophoneUsageDescription" not in info and "NSCameraUsageDescription" not in info, "No microphone or camera permission is requested")
check(info["UIApplicationSceneManifest"]["UIApplicationSupportsMultipleScenes"] is False, "Explicit single-scene SwiftUI manifest exists")
check(read_plist("CaptureProbe/CaptureProbe.entitlements")["com.apple.developer.screen-recording"] is True, "Apple sample screen-recording entitlement is declared")
privacy = read_plist("CaptureProbe/PrivacyInfo.xcprivacy")
check(privacy["NSPrivacyTracking"] is False and privacy["NSPrivacyCollectedDataTypes"] == [], "Privacy manifest describes local-only, no-tracking operation")
settings = [obj["buildSettings"] for obj in objects.values() if obj.get("isa") == "XCBuildConfiguration"]
check(all(setting["IPHONEOS_DEPLOYMENT_TARGET"] == "27.0" for setting in settings if "IPHONEOS_DEPLOYMENT_TARGET" in setting), "Deployment target is iOS27")
check(all(setting["DEVELOPMENT_TEAM"] == "" for setting in settings if "DEVELOPMENT_TEAM" in setting), "Signing team remains unconfigured")

report = {"passed": True, "checks": checks, "swiftSDKCompiled": False,
          "signedIPAProduced": False, "physicalDeviceCaptureValidated": False,
          "reason": "Only structural checks ran; macOS/Xcode27 and real device validation are required."}
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--report", type=Path)
args = parser.parse_args()
if args.report:
    args.report.parent.mkdir(parents=True, exist_ok=True)
    args.report.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
print(json.dumps(report, indent=2))
