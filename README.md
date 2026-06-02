# LuClient OAuth Review

LuClient is a Minecraft client project. This repo exists for public OAuth review and only includes documentation plus LuClient-owned authentication notes/code.

It does not include Minecraft source code, decompiled Minecraft classes, Mojang assets, private launcher files, tokens, secrets, or production config.

## What LuClient Uses Microsoft OAuth For

LuClient uses Microsoft OAuth so players can sign in with the Microsoft account connected to their Minecraft profile. The login flow is used to confirm the account and get the Minecraft profile information needed to launch the client as that player.

Players sign in on Microsoft's own login page. LuClient does not collect Microsoft passwords.

## What's In This Repo

- Login-flow documentation.
- Privacy and terms pages.
- Notes for LuClient-owned OAuth/authentication code.

## What's Not In This Repo

- Minecraft source code or assets.
- Decompiled Minecraft files.
- Mojang or Microsoft copyrighted game content.
- Access tokens, refresh tokens, client secrets, private keys, `.env` files, or production config.
- Anything designed to bypass Microsoft, Mojang, Xbox, or Minecraft authentication.

## Permissions

LuClient only requests the permissions needed for login and Minecraft account verification. The OAuth flow is not used to collect passwords or unrelated account data.

## Affiliation

LuClient is an independent project and is not affiliated with Mojang, Microsoft, Xbox, or Minecraft.
