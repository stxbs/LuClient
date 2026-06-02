# Auth Folder

This folder is for LuClient-owned authentication code and notes.

For the public review package, this folder should stay clean. Do not add:

- Decompiled or original Minecraft source code.
- Mojang or Microsoft assets.
- Access tokens or refresh tokens.
- Client secrets or private keys.
- `.env` files.
- Production-only config.

## Expected Behavior

LuClient's auth code should:

- Open Microsoft OAuth in the user's browser.
- Avoid collecting Microsoft passwords.
- Use OAuth tokens only for login and Minecraft account verification.
- Verify the connected Minecraft profile through Minecraft services.
- Store only the local account/session data needed for the selected profile, if persistent login is enabled.

This repo is meant to show the authentication approach without exposing private project files or copyrighted Minecraft code.
