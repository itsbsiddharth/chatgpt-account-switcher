# ChatGPT Account Switcher

Switch between ChatGPT and Codex accounts on Windows. Press **Ctrl + Alt + U** to see how much of each account’s five-hour and weekly allowance is left.

## [Download for Windows x64 ↓](https://github.com/itsbsiddharth/chatgpt-account-switcher/releases/latest/download/ChatGPT-Account-Switcher-Setup.exe)

[Portable version](https://github.com/itsbsiddharth/chatgpt-account-switcher/releases/latest/download/ChatGPT-Account-Switcher.exe) · [Release notes and checksums](https://github.com/itsbsiddharth/chatgpt-account-switcher/releases/latest) · [Report a bug](https://github.com/itsbsiddharth/chatgpt-account-switcher/issues)

Windows 10 or 11 x64 · Requires the Microsoft Store **OpenAI.Codex** desktop package and a file-based ChatGPT sign-in. Independent beta, unaffiliated with OpenAI.

![Quick view showing four example accounts and their usage](docs/quick-view.png)

## Get started

1. Open the ChatGPT/Codex desktop app and sign in to your first account.
2. Click **Download for Windows x64** above. Open **ChatGPT-Account-Switcher-Setup.exe** from Downloads and click **OK**. Setup installs for your Windows user, adds a Start menu shortcut and opens the dashboard.
3. Click **+ Add account** below the list. Choose your other account in the OpenAI sign-in page. Repeat for each account you want to keep on this PC.
4. **Save drafts and finish running tasks first.** Click **Switch** once. This requests a normal ChatGPT quit, changes the default local Codex sign-in and reopens ChatGPT. It also affects Codex terminals that use that sign-in. Check the account in ChatGPT before starting sensitive work.

Prefer to skip setup? Save the portable EXE somewhere permanent and run it directly. Both versions use the same local profile store. GitHub’s **Code → Download ZIP** contains the source files only.

The Windows binaries are unsigned. If Windows shows an unknown publisher warning, check the file against the release checksum before deciding whether to run it. You can also build from source below.

<details>
<summary>Check the installer with PowerShell</summary>

Run this in the folder containing the download. Compare the result with the installer entry in **SHA256SUMS.txt** on the same release.

~~~powershell
Get-FileHash .\ChatGPT-Account-Switcher-Setup.exe -Algorithm SHA256
~~~

</details>

## Everyday use

![Dashboard with example accounts, Switch buttons and Add account](docs/dashboard.png)

- **Ctrl + Alt + U** or a click on the tray icon opens Quick view. Closing the dashboard leaves the app in the tray. Right-click the icon and choose **Quit** to exit.
- Click an account name in the dashboard for credits, exact reset times and the last usage check. The gear lets you show local times, reset counts and full email addresses or change the shortcut.
- Percentages show **how much is left**. The active account refreshes about every five seconds while focused. Other accounts refresh less often. Countdown timers tick locally. Offline readings can be stale.
- For a long list, type the start of a name to bring it into view, or use Home, End, Page Up and Page Down.

* In the dashboard, **Start session** and **Start all sessions** request a short, ephemeral Codex turn in an eligible profile. This consumes ordinary usage allowance, prefers a lightweight available model and skips running windows, exhausted limits, stale readings and recent attempts. The desktop account is not switched. Verify the new reset time from a fresh reading.

## If switching stops

- **No account appears** — Confirm the Store desktop app is installed and signed in. Browser-only sessions, API keys, custom Codex homes and keyring storage are unsupported.
- **ChatGPT stays open** — Finish any active work, quit ChatGPT from its tray menu and close related Codex terminals or editor sessions. Try again.
- **Sign-in needed** — Use **Sign in** for that profile. If the wrong account appears after a restart, stop and confirm the email in ChatGPT settings.

Desktop updates can affect switching. The app attempts to restore window placement. ChatGPT controls access to projects, history and drafts. See [what was tested](docs/verification.md).

## Privacy and removal

The switcher uses the installed Codex client. It swaps local sign-in files between the default `%USERPROFILE%\.codex` folder and profiles under `%LOCALAPPDATA%\AccountDesk`. These folders contain sensitive credentials. Never share them or attach them to bug reports. Report issues with your Windows version, desktop version and redacted error text.

To update, quit the switcher from the tray and run the new installer. To remove it, disable startup in Settings, quit the switcher, then remove `%LOCALAPPDATA%\Programs\ChatGPT Account Switcher` and its Start menu shortcut, or delete the portable EXE. This leaves sign-ins on disk. Sign out of saved accounts before removal if you want to disconnect them.

## Build from source

Run in PowerShell from the repository root on Windows with the .NET Framework 4.x compiler.

~~~powershell
.\ProfileSwitcher\Build.ps1
.\ProfilePackage\Build.ps1
~~~

The portable app is in `ProfileSwitcher` and the installer is in `dist`. To run the offline checks and disposable switching lab:

~~~powershell
Push-Location .\ProfileSwitcher
try {
    .\Build.ps1 test
    .\Diagnostics.exe
    .\Build.ps1 lab
    .\Lab.exe
} finally { Pop-Location }
~~~

[Third-party notices](ProfileSwitcher/NOTICES.txt)
