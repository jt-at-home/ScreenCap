# Release checklist

This checkout is prepared for the first public release but **nothing has been
pushed**. There is no git remote configured. Review the README and screenshots,
then use this checklist when you are ready to publish.

## 1. Review the release

- [ ] Read [README.md](../README.md) and check that the screenshots in
      [`docs/screenshots/`](screenshots/) represent the current UI.
- [ ] Check [LICENSE](../LICENSE) (MIT) and [CHANGELOG.md](../CHANGELOG.md).
- [ ] Confirm the version in [Directory.Build.props](../Directory.Build.props)
      (`1.0.0`) matches the release you intend to publish (`v1.0.0`).
- [ ] Confirm the README download filename matches the version.

## 2. Build and verify locally

```bash
# Build Release and run the test suite.
./scripts/build.sh

# Build the self-contained AppImage (+ .sha256 checksum).
./scripts/build-appimage.sh

# Smoke test it on an X11 session.
chmod +x dist/ScreenCap-1.0.0-x86_64.AppImage
./dist/ScreenCap-1.0.0-x86_64.AppImage
```

Check that:

- [ ] All tests pass and the build reports no warnings.
- [ ] The AppImage starts, captures the screen, saves/copies, and annotates.
- [ ] Region capture and a delayed capture work.
- [ ] Closing to the tray and launching again restores the existing window.
- [ ] `dist/ScreenCap-1.0.0-x86_64.AppImage.sha256` matches the AppImage:

```bash
cd dist
sha256sum -c ScreenCap-1.0.0-x86_64.AppImage.sha256
```

## 3. Commit and tag

```bash
git status
git add ...
git commit -m "Prepare 1.0.0 public release"
git tag -a v1.0.0 -m "ScreenCap 1.0.0"
```

Only tag once the commit you want to publish is on `main`. The release
workflow checks that the tag (`v1.0.0`) matches the project version.

## 4. Create the GitHub repository and push

Create an empty public repository at
<https://github.com/new> named **ScreenCap** (do not add a README, license or
`.gitignore`; the checkout already has them).

```bash
git remote add origin git@github.com:jt-at-home/ScreenCap.git
git push -u origin main
git push origin v1.0.0
```

The repository has a local `feature/wayland-support` branch. It is **not part of
1.0.0**; do not push it with the initial release.

## 5. Watch the release workflow

Pushing the `v1.0.0` tag starts
[`.github/workflows/release.yml`](../.github/workflows/release.yml), which:

1. Builds the self-contained AppImage on `ubuntu-24.04`.
2. Writes `ScreenCap-1.0.0-x86_64.AppImage.sha256`.
3. Publishes a GitHub release with both files attached.
4. Uploads the same files as a workflow artifact.

Check the **Actions** tab. When the workflow succeeds, open the release page
and verify:

- [ ] The release is named `ScreenCap v1.0.0` and points at the tag.
- [ ] Both the `.AppImage` and `.sha256` assets are present.
- [ ] Download the AppImage from the release and verify it:

```bash
chmod +x ScreenCap-1.0.0-x86_64.AppImage
sha256sum -c ScreenCap-1.0.0-x86_64.AppImage.sha256
./ScreenCap-1.0.0-x86_64.AppImage
```

- [ ] Edit the automatically generated release notes if they need a short
      "Highlights" section.

## 6. Repository settings

- [ ] Description: **A fast X11 screenshot and annotation tool for Linux,
      written in C#/.NET and Avalonia.**
- [ ] Topics: `linux`, `screenshot`, `screen-capture`, `x11`, `avalonia`,
      `dotnet`, `appimage`, `annotation`.
- [ ] Social preview: upload
      [`docs/screenshots/social-preview.png`](screenshots/social-preview.png).
- [ ] Enable Issues (and Discussions if you want them).
- [ ] Confirm the CI workflow passes on `main`.

## Manual release fallback

If the release workflow cannot run, build locally and create the release with
the GitHub CLI:

```bash
./scripts/build-appimage.sh
cd dist
sha256sum -c ScreenCap-1.0.0-x86_64.AppImage.sha256
gh release create v1.0.0 \
  ScreenCap-1.0.0-x86_64.AppImage \
  ScreenCap-1.0.0-x86_64.AppImage.sha256 \
  --title "ScreenCap 1.0.0" \
  --notes-file ../CHANGELOG.md
```

`dist/` is git-ignored; release assets are uploaded, not committed.

## Future releases

1. Bump `<Version>` in `Directory.Build.props`.
2. Add the new version to `CHANGELOG.md`.
3. Update the AppImage filename in the README download command.
4. Run the local checks above, commit, tag `vX.Y.Z`, and push the tag.
