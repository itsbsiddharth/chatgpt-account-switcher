# Verification

## Live Windows checks

- ChatGPT Account Switcher launched on the Windows Store ChatGPT/Codex package 26.1215.5372.0 with three existing accounts. All three produced authenticated usage readings.
- Both active reset timestamps and weekly usage matched the live desktop usage tool. Five-hour usage changed during the comparison. Account details show the last reading time.
- The local app exposes Switch, the active state, five-hour and weekly windows, reset passes and account details. Google integrations, manual Sync, search, pinned chats and spend controls are absent.
- The new runtime was exercised without terminating the owner's ongoing ChatGPT session. The real one-click desktop restart and ChatGPT's own restoration are pending a user-initiated switch. Background verification checks the fresh default sign-in after the new ChatGPT window appears. The running window can supply extra identity evidence when its account details are visible.

## Isolated checks

- Account exchange, rollback, interruption, incompatible storage, stale data, identity attribution, disambiguated names, cache recovery and cancellation are tested with synthetic profiles.
- The WPF lab starts a separate app, issues its graceful Quit command, exchanges dummy files, reopens a new process and reads the displayed identity independently. It verifies that the old identity was retained in its parked profile.
- The keyboard-only variant verified both outcomes. When Windows denied focus, the existing accounts were unchanged. With a foreground window, the shortcut closed the test app and the new process displayed the expected login in 886 ms.
- Initial layouts were measured with 1, 3, 4, 10, 50 and 100 mock accounts. Only rows in the viewport are constructed. A representative 100-account run measured 22 ms for the dashboard and 32 ms for Quick view, excluding Windows activation and the network.
- Setup installs twice into a disposable folder and checks every extracted file against the payload.
