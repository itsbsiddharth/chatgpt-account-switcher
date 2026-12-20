# ChatGPT Account Switcher

This Windows WPF app switches between signed-in ChatGPT and Codex accounts. The GitHub repository is public.

## Project layout

- ProfileSwitcher contains the tray app and account switching code.
- ProfilePackage builds the Windows installer.
- docs contains screenshots and verification notes. Use example accounts in screenshots.
- README.md covers setup, use, and troubleshooting.

## Build and verify

From the repository root on Windows, run the following in PowerShell.

~~~powershell
.\ProfileSwitcher\Build.ps1
.\ProfileSwitcher\Build.ps1 test
Push-Location .\ProfileSwitcher
try {
    .\Diagnostics.exe
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostics failed' }
} finally {
    Pop-Location
}
~~~

For installer changes, run .\ProfilePackage\Build.ps1. It checks the installer in a disposable folder. Use the lab in README.md to test the switch flow with dummy profiles.

## Account data

- Keep real authentication files, backup folders, local account exports, and app data outside the checkout. Use synthetic data for tests and examples.
- Keep credentials out of logs, Git diffs, commits, screenshots, and GitHub uploads. Check staged file paths before committing and include only the files required for the change.
- Preserve active sign-ins and saved profiles during routine development. Use disposable profiles to test account changes. Account exports contain private settings and identifiers. Sign in through OpenAI on the destination PC.
