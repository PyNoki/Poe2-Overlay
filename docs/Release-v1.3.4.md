## Recovery for plain scan keys

- **F6** and every other selectable stash and rewards key can now start a scan when Windows registers the shortcut but misses its usual message.
- The backup checks the selected key and modifiers while PoE2 has focus. Normal shortcuts still work immediately. Held keys and delayed duplicate messages are filtered to keep a single press from closing the results.
- **Ctrl+Alt+F6** continues to work. To use only that combination, uncheck **Use F6 without Ctrl+Alt** in **Settings → Game shortcuts**.

If the backup handles a press, **Debug Log** shows **F6 received via backup** or the equivalent for your selected key. [Read the troubleshooting guide](https://github.com/PyNoki/Poe2-Overlay/blob/v1.3.4/docs/Guide.md#debug-log).
