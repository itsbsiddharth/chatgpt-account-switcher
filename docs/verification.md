# Verification

## v0.1.2

- 254 offline checks passed. Synthetic WPF clicks exercised single and bulk selection, row progress and completion. A simulated worker recorded the requested accounts and tested duplicate entries, cancellation, skipped requests, errors and delayed readings. No real model prompt was sent.
- The desktop lab switched two dummy profiles in 1.12 s through the menu and 1.90 s after an ignored quit command. The refusal fixture left both profiles unchanged. These runs exclude live authentication and the desktop app’s own shutdown time.
- With seven synthetic profiles, ten WPF layout updates took 78.6 ms for one row versus 365.5 ms for full redraws on the same run. Diagnostics used 2.06 s of CPU and peaked at 82.7 MiB, including the layout tests and image generation.
- The live read-only probe confirmed both meters and distinct identities across all profiles. The dashboard showed the last readings during startup, then cleared the historical labels. The refresh control disabled during a check and re-enabled afterwards.
- In a 30-second sample after refreshing, the switcher used 47 ms of CPU time and ended at a 74.4 MiB working set. This covers the switcher process only. Codex runs separately. Timing and memory use vary by machine and load.
- Setup passed two installations in a disposable directory. Each payload file matched its original.

To reproduce the local checks, follow [Build from source](../README.md#build-from-source). A real desktop restart and a metered turn remain manual checks. Save work and finish any voice session first. After switching, check the account in ChatGPT. For a session start, confirm that only the selected row progresses, then compare the reported reset and percentage with Codex.

## Earlier client compatibility and focus regression

The cached Codex CLI 0.167.0-alpha.3.2 returned an email and workspace ID without the user ID required by the switcher. The bundled 0.179.0-alpha.5.1 client returned all three and confirmed the active session. This explains why the previous build could show cached percentages, mark every row offline and stop before requesting a desktop quit.

An explicit CLI setting still takes priority. Otherwise the switcher uses the bundled client and reserves the local cache for a missing or inaccessible executable. Incomplete replies never count as a signed-out account. The switcher keeps all identity checks in place.

- 232 offline checks passed, including client selection, partial replies, login state, stale data recovery and profile transfer. The seven-row layout was also exercised with a visible status message.
- The ignored-command fixture reproduced the quit timeout when another window held focus. The fallback now invokes the original window’s menu directly. Keyboard input still requires foreground ownership. The menu and ignored-command tests completed in 1.16 s and 1.97 s respectively. The refusal test kept both original profiles.
- A local read-only check verified distinct identities and both meters for every saved profile. To repeat it on your own PC, run `.\Build.ps1 read-only` followed by `.\Verify.exe --meters-only` in the ProfileSwitcher folder. This asks Codex for account and usage information. It prints aggregate counts and does not send model prompts, change the desktop account or open a login page.
- A real restart and a metered turn remain separate manual checks. Save work and end live voice sessions first.

## Previous merge build

Neither the transfer commits nor the session controls changed the quit routine. The prior routine could open File before sending input, restore an already maximized window and repeat the shortcut after dispatch. The timeout means a desktop process was still detected. It does not identify what prevented exit.

The updated routine keeps one window target, restores only minimized windows and waits briefly for focus and released modifiers. If the first command leaves the same foreground window interactive, it tries the menu once. It still requires process exit before changing profiles.

- 218 offline checks passed, covering cancellation, held modifiers, denied focus, rollback, profile transfer, manual session eligibility, usage evidence and reset alerts.
- The dummy WPF transition took 794 ms via the menu and 1,667 ms after simulated ignored input. A fixture that refused Quit kept both original profiles. These are single samples, excluding real sign-in and network latency.
- Diagnostics used 609 ms of CPU and peaked at 79.5 MiB. Processing 300 simulated readings for 100 profiles took 6 ms. These measurements cover the test process only.
- Alerts add no timer or network calls. Existing refreshes handle at most three due profiles per batch. Normal focused intervals are 5 seconds for the active profile and 120 seconds for others. In the tray they are 50 and 360 seconds. Low balances and imminent resets can shorten them. Read failures back off from 30 seconds to one hour.
- No live profile was switched and no model request was sent. After saving work and ending voice sessions, check a switch from Quick view with the desktop maximized, confirm the selected account in ChatGPT and switch back. Check a manual start against the next fresh five-hour reading. Test transfer between two PCs using your own sign-ins.

## Earlier live Windows checks

- ChatGPT Account Switcher launched on the Windows Store ChatGPT/Codex package 26.1215.5372.0 with three existing accounts. All three produced authenticated usage readings.
- Both active reset timestamps and weekly usage matched the live desktop usage tool. Five-hour usage changed during the comparison. Account details show the last reading time.
- The local app exposes Switch, the active state, five-hour and weekly windows, reset passes and account details. Google integrations, manual Sync, search, pinned chats and spend controls are absent.
- The new runtime was exercised without terminating the owner's ongoing ChatGPT session. The real one-click desktop restart and ChatGPT's own restoration are pending a user-initiated switch. Background verification checks the fresh default sign-in after the new ChatGPT window appears. The running window can supply extra identity evidence when its account details are visible.

## Earlier isolated checks

- Account exchange, rollback, interruption, incompatible storage, stale data, identity attribution, disambiguated names, cache recovery and cancellation are tested with synthetic profiles.
- The WPF lab starts a separate app, issues its graceful Quit command, exchanges dummy files, reopens a new process and reads the displayed identity independently. It verifies that the old identity was retained in its parked profile.
- The keyboard-only variant verified both outcomes. When Windows denied focus, the existing accounts were unchanged. With a foreground window, the shortcut closed the test app and the new process displayed the expected login in 886 ms.
- Initial layouts were measured with 1, 3, 4, 10, 50 and 100 mock accounts. Only rows in the viewport are constructed. A representative 100-account run measured 22 ms for the dashboard and 32 ms for Quick view, excluding Windows activation and the network.
- Setup installs twice into a disposable folder and checks every extracted file against the payload.
