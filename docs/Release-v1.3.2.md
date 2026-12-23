## More reliable slot verification and clearer shortcut diagnostics

- While prices are visible, hover a slot and press **Ctrl+C**. The overlay can now detect a fresh copy from the game even if it misses the keyboard event. Keep the pointer still until verification finishes.
- **Debug Log** shows when the overlay detects a scan key press but Windows never delivers the shortcut. It also explains disabled keys, unbound combinations and missed slot copies. Clipboard contents stay out of the log.
- The default scan shortcuts are **F6** and **Ctrl+Alt+F6**. **Ctrl+F6** alone is unbound. If F6 conflicts with another app, try **F8** under **Settings → Game shortcuts**. You can also choose **F9** for **Verify slot**.

[Read the troubleshooting guide](https://github.com/PyNoki/Poe2-Overlay/blob/v1.3.2/docs/Guide.md#debug-log).
