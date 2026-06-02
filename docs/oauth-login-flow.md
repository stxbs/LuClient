# OAuth Login Flow

This is the login flow LuClient uses for Microsoft/Minecraft accounts.

## Short Version

LuClient opens Microsoft login in the user's browser. The user signs in with Microsoft, then LuClient uses the returned OAuth result to verify the connected Minecraft profile.

LuClient never handles the user's Microsoft password.

## Step By Step

1. The player clicks **Microsoft Login** in LuClient.
2. LuClient opens the Microsoft sign-in page in the player's browser.
3. The player signs in directly with Microsoft.
4. Microsoft redirects the browser back to LuClient through a local `http://localhost` callback.
5. LuClient exchanges the returned authorization code for OAuth tokens.
6. LuClient uses the Microsoft token to authenticate with Xbox Live.
7. LuClient uses the Xbox/XSTS result to authenticate with Minecraft services.
8. Minecraft services return the player's Minecraft profile ID and username.
9. LuClient saves only the profile/session data needed to keep the selected account available, if account persistence is enabled.
10. LuClient launches the client with that authenticated Minecraft profile.

## Why `http://localhost` Is Used

LuClient is a desktop launcher, so the browser needs a safe way to return the login result back to the app. A local callback lets the login finish without asking the player to copy a device code manually.

## Data Scope

The flow is only used for sign-in and Minecraft account verification. This repo does not include tokens, secrets, private keys, Minecraft source code, or Minecraft assets.
