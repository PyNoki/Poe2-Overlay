# Trade browser link

See [setup](Guide.md#trade-browser) to connect a compatible tab. The optional Windows panel lets a player change the state of a browser integration without leaving PoE2. The browser owns the search, settings and cooldown. The link has no endpoint for controlling the game or sending keys.

## Connecting a tab

Only connect when the user selects a tab. Use a new random 128-bit ID encoded as 32 lowercase hexadecimal characters for each connection. Keep it in memory. Never include the search URL, page text, authentication data or account details.

The listener binds exclusively to IPv4 loopback at `http://127.0.0.1:47831`. It accepts the HTTPS origins of `pathofexile2.com` and `pathofexile.com` with or without `www.`. Browser origin checks restrict ordinary cross-site requests. They do not authenticate other software on the PC.

1. Open an EventSource to `/v1/events/{id}` with credentials omitted. A `ready` message grants the connection. On `busy`, close the stream and let the user unlink the other tab.
2. Report status immediately, after each change and in response to every `ping` (about every two seconds). The overlay drops the session after seven seconds without a report.
3. Close the stream and post `bye` to the state endpoint on unlink or page exit. On disconnect, close the old EventSource and use a new ID if retrying. Never replay commands.

## Status reports

Send a plain-text POST to `/v1/state/{id}` with a body of `sequence,armed,live,mode,remainingMs`. For example, `4,1,1,pause,3900` shows both switches on with 3.9 seconds of cooldown left.

- **sequence** increases with every report, starting at 1.
- **armed** and **live** are independent values, either 0 or 1.
- **mode** is one of `wait`, `search`, `pause`, `limited`, `off` or `error`. Use `off` for a disabled filter.
- **remainingMs** is an integer from 0 through 3600000. Use 0 outside a cooldown.

The response is HTTP 204 on success, 409 for a stale session or report, or 400 for invalid input.

## User actions

The stream sends `arm`, `disarm`, `start` or `stop` followed by a comma and the current Unix timestamp in milliseconds. Apply only fresh requests to the selected tab. Request the indicated state explicitly, ignore duplicates and check that the requested action is available. Never restart an active search or override a rate limit. Only report the resulting state after observing it. The Windows controls wait for confirmation for up to 2.5 seconds and never retry a command.
