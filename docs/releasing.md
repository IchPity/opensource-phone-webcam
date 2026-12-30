# Publishing a version

A version is built by GitHub, not on a PC. You start it with a tag, GitHub prepares everything as a draft, and you publish the draft after trying it out.

## Once: create the signing key

Android only installs an update if it is signed with the same key as the installed app. The key does not exist yet. This creates it and stores it in the secret settings of the repository, where only the release workflow uses it:

```powershell
powershell -ExecutionPolicy Bypass -File .github\scripts\create-signing-key.ps1
```

You need [Android Studio](https://developer.android.com/studio) and the [GitHub CLI](https://cli.github.com), signed in with `gh auth login`.

> [!IMPORTANT]
> The script tells you in which folder the key and its password are. Copy this folder to a safe place outside of your PC, and give it to nobody. If the key is lost, nobody who has the app can get an update.

## For every version

1. Write the new number into the file `VERSION`, for example `0.2.0`. Both apps and the installer read it from there. Commit it, push it to `main`, and wait until all checks are green.
2. Start the release with a tag. It is the letter `v` and the same number:

   ```powershell
   git tag v0.2.0
   git push origin v0.2.0
   ```

3. After about ten minutes there is a draft under [Releases](https://github.com/IchPity/opensource-phone-webcam/releases). If the run stopped with an error, its message says what to do.
4. Download both files from the draft, install them, and use the camera once.
5. Edit the draft: write what is new, and publish it. From then on, the link in the desktop app leads to this version.

If something is wrong with the draft, delete it together with its tag, fix the problem, and start again at step 2:

```powershell
gh release delete v0.2.0 --cleanup-tag
git tag --delete v0.2.0
```

## The warning of Windows

The installer has no signature that Windows knows, so Windows warns before it starts (see the [user guide](user-guide.md)). A certificate that avoids the warning costs money every year. Open source projects can apply for a free one, for example at the [SignPath Foundation](https://signpath.org).
