# TelegramDownloader

A small .NET 10 console app that logs into your Telegram account and downloads videos from any chat or channel you have access to.

> ⚠️ **Personal-use tool.** It uses *your* Telegram account, not the Bot API. Don't use it to scrape content you don't have the right to download.

---

## Features

- Login with phone number + verification code (2FA supported); session is persisted so you only sign in once.
- Browse recent chats / channels / groups.
- Scan the last *N* messages of a peer and list its media (filter by **video / photo / audio / document / all**).
- **Search inside a chat** with `Messages_Search` and download matching media.
- **Download by `t.me/…` message link** (public `t.me/<user>/<id>` and private `t.me/c/<chanId>/<id>`).
- Bulk-select downloads via `1,3`, `1-5`, or `all`.
- **Parallel downloads** with configurable concurrency.
- **Dedup across runs** — a JSON manifest in the output dir tracks `(chatId, msgId)` so already-downloaded items are skipped.
- Live progress bar with throughput (MB/s) for single downloads; aggregate counter for parallel batches.
- Configurable via `appsettings.json`, user-secrets, environment variables, or a local override file.
- Graceful Ctrl+C shutdown.

---

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- A Telegram API ID & API Hash — get them at <https://my.telegram.org> → **API development tools**.

---

## Configuration

The app reads configuration from these sources, in order (later wins):

1. `appsettings.json`
2. `appsettings.Local.json` *(git-ignored, ideal for local overrides)*
3. User-secrets
4. Environment variables

No database or encryption-key setup is required. Sessions are saved as local files under the output directory.

### Settings

| Key                          | Description                                            | Default                                    |
|------------------------------|--------------------------------------------------------|--------------------------------------------|
| `Telegram:ApiId`             | Numeric API ID from my.telegram.org                    | *(required)*                               |
| `Telegram:ApiHash`           | API hash from my.telegram.org                          | *(required)*                               |
| `Telegram:OutputDirectory`   | Where downloads and bot session files are saved        | `%USERPROFILE%\TelegramDownloads`          |
| `Telegram:SessionPathname`   | Console session file (relative paths use `OutputDirectory`) | `telegram_session.dat`                 |
| `Bot:Token`                  | Telegram Bot API token; required only for the bot app   | *(required for Bot)*                       |

### Setting credentials

**Option A – user-secrets (recommended for dev):**

```powershell
cd src\ConsoleUI
dotnet user-secrets set "Telegram:ApiId" "1234567"
dotnet user-secrets set "Telegram:ApiHash" "your-api-hash"
```

For the bot, run the same commands from `src\Bot` and also set its token:

```powershell
dotnet user-secrets set "Bot:Token" "your-bot-token"
```

**Option B – environment variables:**

```powershell
$env:Telegram__ApiId   = "1234567"
$env:Telegram__ApiHash = "your-api-hash"
```

**Option C – `src/ConsoleUI/appsettings.Local.json` or `src/Bot/appsettings.Local.json`** (git-ignored):

```json
{
  "Telegram": {
    "ApiId": 1234567,
    "ApiHash": "your-api-hash"
  }
}
```

The bot file also needs a `Bot` section containing its `Token`. Missing credentials produce a clear configuration error when the app starts using Telegram.

---

## Running

```powershell
git clone https://github.com/abbosbeck/WTelegram.git
cd WTelegram\src\ConsoleUI
dotnet run
```

To run the bot instead, use `cd ..\Bot` followed by `dotnet run`.

On first launch you'll be prompted for:

1. Phone number (international format, e.g. `+998901234567`)
2. The verification code Telegram sends you
3. Your 2FA password (only if enabled)

Subsequent runs reuse the session file and skip the login prompts.

### Menu

```
1 – Download video from a chat/channel
2 – List recent chats
0 – Exit
```

**Download flow:**

1. Pick `1`.
2. Enter a chat by `@username` or numeric ID.
3. Choose how many recent messages to scan (default `50`).
4. Pick which videos to download: `2`, `1,3,7`, `1-5`, or `all`.

Videos land in `OutputDirectory`. Existing filenames are suffixed with the message ID to avoid collisions.

---

## Android app (experimental)

The Android client is a separate .NET MAUI project and solution, so it does not change the existing console or bot applications. It reuses the Telegram session, chat, search, story, message-link, and media-download services.

The mobile UI supports browsing chats, searching messages, downloading selected media, viewing active or pinned stories, and resolving public or private `t.me` message links. Web-video URL downloads remain available only in the existing desktop console app.

### Build and run

- Install the .NET 10 SDK, the Android workload (`dotnet workload install android`), a JDK, and the Android SDK (through Android Studio or Visual Studio's Android tooling).
- From the repository root, restore Android workloads for the Android-only solution with `dotnet workload restore WTelegram.Android.slnx`. Don't run workload restore without a project or solution: this repository also has a legacy solution file that is not used by the current apps.
- Open `WTelegram.Android.slnx` in Visual Studio, select an Android emulator or device, and run `src/AndroidApp/AndroidApp.csproj`.
- Or build from the repository root with `dotnet build src/AndroidApp/AndroidApp.csproj -f net10.0-android36.0`.
- On first launch, enter the Telegram API ID and hash, then sign in with your phone number, Telegram code, and 2-step password if requested.

The Android app stores the API hash using Android secure storage and keeps Telegram session data and downloads inside its private app storage. Use **Share latest download** to export or save the downloaded file elsewhere. Android builds require the Android SDK and JDK in addition to the .NET workload.

---

## Security notes

- **Never commit your `ApiHash`** — it's effectively a credential. Use user-secrets, env vars, or `appsettings.Local.json`.
- Local session files contain your authentication keys. The console uses `telegram_session.dat`; the bot uses one file per user under `TelegramDownloads\sessions`. Treat them like passwords:
  - `.gitignore` already excludes `*.session` and `telegram_session*`.
  - Don't share them, commit them, or place them in an untrusted synced folder.
- If you previously committed a real `ApiHash`, **rotate it at my.telegram.org** and consider rewriting git history (`git filter-repo` / BFG).

---

## Tech stack

- .NET 10 / C# 14
-  MTProto
- `Microsoft.Extensions.Hosting` (Generic Host, DI, options, logging)
- `Microsoft.Extensions.Configuration.UserSecrets`

---

## License

This is a personal proof-of-concept. Add a license of your choice (e.g. MIT) before publishing.
