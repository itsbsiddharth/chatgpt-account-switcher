# ChatGPT Account Switcher

Switch between ChatGPT and Codex accounts on Windows. Press **Ctrl + Alt + U** to see how much of each account’s five-hour and weekly allowance is left.

[Try the account switcher demo](https://chatgpt-account-switcher.vercel.app/)

## [Download for Windows x64 ↓](https://github.com/itsbsiddharth/chatgpt-account-switcher/releases/latest/download/ChatGPT-Account-Switcher-Setup.exe)

[Portable version](https://github.com/itsbsiddharth/chatgpt-account-switcher/releases/latest/download/ChatGPT-Account-Switcher.exe) · [Release notes and checksums](https://github.com/itsbsiddharth/chatgpt-account-switcher/releases/latest) · [Report a bug](https://github.com/itsbsiddharth/chatgpt-account-switcher/issues)

Windows 10 or 11 x64 · Requires the Microsoft Store **OpenAI.Codex** desktop package and a file-based ChatGPT sign-in. Independent beta, unaffiliated with OpenAI.

**Updating from v0.1.1?** Quit the switcher from its tray menu, then run the [v0.1.2 installer](https://github.com/itsbsiddharth/chatgpt-account-switcher/releases/tag/v0.1.2) or replace your portable EXE. Your saved profiles stay on this PC. Existing accounts need no import.

![Quick view showing four example accounts and their usage](docs/quick-view.png)

## Get started

1. Open the ChatGPT/Codex desktop app and sign in to your first account.
2. Click **Download for Windows x64** above. Open **ChatGPT-Account-Switcher-Setup.exe** from Downloads and click **OK**. Setup installs for your Windows user, adds a Start menu shortcut and opens the dashboard.
3. Click **+ Add account** below the list. Choose your other account in the OpenAI sign-in page. Repeat for each account you want to keep on this PC.
4. Save drafts and finish voice sessions and running tasks. Click **Switch** next to an account in the dashboard or Quick view. The switcher asks ChatGPT to quit normally, checks that it closed, changes the default Codex sign-in and reopens ChatGPT. This also affects Codex terminals using that sign-in. Check the account in ChatGPT before starting sensitive work.

Prefer to skip setup? Save the portable EXE somewhere permanent and run it directly. Both versions use the same local profile store. GitHub’s **Code → Download ZIP** contains the source files only.

The Windows binaries are unsigned. If Windows shows an unknown publisher warning, check the file against the release checksum before deciding whether to run it. You can also build from source below.

<details>
<summary>Check the installer with PowerShell</summary>

Run this in the folder containing the download. Compare the result with the installer entry in **SHA256SUMS.txt** on the same release.

~~~powershell
Get-FileHash .\ChatGPT-Account-Switcher-Setup.exe -Algorithm SHA256
~~~

</details>

## Dashboard and Quick view

![Dashboard with example accounts, Switch buttons and Add account](docs/dashboard.png)

- Click the tray icon or press **Ctrl + Alt + U** for Quick view. **Switch** works in both views. **Open** brings up ChatGPT with the current account. The shortcut is optional.
- Click a name on the dashboard to change its display name or sort order. Leave the order blank for automatic sorting. Details include reset times, credits, the last usage check and any additional limits Codex reports.
- Type the beginning of a name to jump to it. Home, End, Page Up and Page Down also work.
- Use **Settings** (the gear) for the shortcut, Windows startup, full email addresses, local reset times, available reset counts and low-allowance alerts.
- Closing the dashboard leaves the switcher in the tray. Right-click the tray icon and choose **Quit** to exit.

### Reading usage

Percentages show **how much is left**. The switcher shows the last readings immediately and checks Codex in the background. **Last known** marks a reading that needs another check. **Reset due** means the reported time has passed and the new allowance is still pending.

While either view has focus, the active account normally refreshes about every five seconds and others about every two minutes. Opening a view prioritizes the active account and brings forward checks for other profiles last checked a minute ago or more. The app slows down in the tray, checks near reset times and waits longer after failures. Countdowns update locally every second. Network delays and rounding can affect what you see.

Use the refresh icon on the dashboard or press **F5** in either view for an earlier check. Recent readings are reused and failed checks keep their retry delay. Refreshing usage sends no model requests.

## Move accounts to another PC

Use the updated build on both PCs. Sign in to the desktop app on the new PC first.

1. Open **Settings → Export accounts**, select accounts and click **Save file**.
2. Move `profiles.accounts.json` privately to the new PC. It contains email addresses, account fingerprints, display names and order in plain text. Keep it out of public repos and bug reports.
3. Open **Settings → Import accounts**, review the list and click **Import**. Existing local preferences take priority.
4. Close Settings and choose **Finish sign-in** on the dashboard. Sign in through OpenAI for each missing account. The list survives restarts. **Skip** dismisses a reminder.

The file carries no passwords, login tokens, chats or usage history. Older `.layout.json` files still restore names and order.

## Five-hour sessions

On the dashboard, click **Start session** for one account. Only that row shows **Starting…**. Other account changes wait until the request finishes. **Start all sessions** shows the number of eligible accounts and works through them one at a time. **Cancel** stops remaining work. Requests already sent may still count.

![Example dashboard with a single request in progress on profile2](docs/session-progress.png)

Each start checks the saved identity and allowance again. It sends one short `OK` message in a temporary, read-only Codex thread and asks for an `OK` reply without tools. It uses ordinary model allowance, which varies by model. It leaves the desktop account alone and cannot guarantee when a five-hour window starts or resets.

- **Completed** means Codex reported a successful request. The switcher checks usage again. A small request can leave the display at 100%. Click the account name within two minutes for the latest evidence.
- **Skipped** means the account no longer qualified when checked. **Failed** means the request could not be confirmed. Hover over the row result for details.
- Hover over a disabled **Start session** to see why. A start needs a verified profile, a fresh 100% five-hour reading, permission for ordinary usage and weekly allowance left. A running countdown blocks a start. A missing reset or one almost exactly five hours away can indicate an unused window. The bulk action skips duplicate identities. The switcher waits two minutes between attempts for the same identity.

Starts are manual. For automatic **notifications**, enable **Settings → Notify when five-hour usage resets** and click **Save**. An alert requires both a higher allowance and a new reset time after the previous one passed. Turn the option off to pause. Alerts use existing readings and send no prompts.

## If switching stops

- **No account appears** — Confirm the Store desktop app is installed and signed in. Browser-only sessions, API keys, custom Codex homes and keyring storage are unsupported.
- **ChatGPT stays open** — Check for a dialog or unfinished task. If only the tray remains, use its Quit command. Close independent Codex terminal or editor sessions when safe and retry. The switcher never force-quits ChatGPT.
- **Client issue** — Codex could not confirm the profile. Update the switcher and restart it from the tray. The switcher prefers the desktop app’s bundled client. An older command-line client may omit required identity information even when you’re signed in.
- **Last known** — The app is displaying a previous reading while it checks again. You can open account details for the most recent error.
- **Sign-in needed** — Codex reported a signed-out or expired session. Use **Sign in** for that saved profile. If the wrong account appears after a restart, stop and confirm the email in ChatGPT settings.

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

The portable app is in `ProfileSwitcher` and the installer is in `dist`. Run the offline checks and disposable switching lab with the following commands.

~~~powershell
Push-Location .\ProfileSwitcher
try {
    .\Build.ps1 test
    .\Diagnostics.exe
    .\Build.ps1 lab
    .\Lab.exe
    .\Lab.exe /ignored
    .\Lab.exe /refuse
} finally { Pop-Location }
~~~

[Feature history](docs/feature-history.md) · [Third-party notices](ProfileSwitcher/NOTICES.txt)
