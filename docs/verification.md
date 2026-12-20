# Verification

## Current Windows build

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
