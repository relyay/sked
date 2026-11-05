# Build artifacts go to dist/. The server is built and run by compose:
#   podman compose up -d

dist := justfile_directory() / "dist"
android_home := env("ANDROID_HOME", env("HOME") / "Android/Sdk")
# The Windows .NET SDK (from WSL: dotnet.exe on PATH, or SKED_DOTNET=/mnt/c/…/dotnet.exe).
dotnet := env("SKED_DOTNET", "dotnet.exe")

# List targets.
default:
    @just --list

# Build every client: iOS, Android, Linux and Windows.
all: ios android linux windows

# Build the iOS app as a release .ipa: dist/Sked.ipa.
ios:
    cd ios && xtool dev build --configuration release --ipa
    cp ios/xtool/Sked.ipa {{dist}}/Sked.ipa
    @echo "→ {{dist}}/Sked.ipa"

# Build the Android app as a release .apk: dist/Sked.apk (signed with the debug key).
android:
    cd android && ANDROID_HOME={{android_home}} ./gradlew --no-daemon -q :app:testDebugUnitTest :app:assembleRelease
    cp android/app/build/outputs/apk/release/app-release.apk {{dist}}/Sked.apk
    @echo "→ {{dist}}/Sked.apk"

# Build the GTK4/libadwaita Linux app: dist/sked (release, runs the core tests first).
linux:
    cd desktop && cargo test --quiet && cargo build --release --quiet
    cp desktop/target/release/sked {{dist}}/sked
    @echo "→ {{dist}}/sked"

# Install the Linux app for the current user (binary, menu entry, icon).
linux-install: linux
    install -Dm755 {{dist}}/sked ~/.local/bin/sked
    install -Dm644 desktop/data/ru.sked.app.desktop ~/.local/share/applications/ru.sked.app.desktop
    install -Dm644 desktop/data/ru.sked.app.png ~/.local/share/icons/hicolor/512x512/apps/ru.sked.app.png
    @echo "→ ~/.local/bin/sked; make sure ~/.local/bin is on PATH"

# Build the WinUI 3 Windows app: dist/Sked-windows-x64/ (self-contained, runs the core tests first).
# Needs Windows (the XAML compiler is Windows-only); run from WSL or Git Bash.
windows:
    cd windows && {{dotnet}} test Sked.Core.Tests --nologo -v q
    rm -rf {{dist}}/Sked-windows-x64
    cd windows && {{dotnet}} publish Sked/Sked.csproj --nologo -v q -c Release -r win-x64 -p:Platform=x64 -o ../dist/Sked-windows-x64
    @echo "→ {{dist}}/Sked-windows-x64/Sked.exe"
