---
id: VILLAGE-CHAT-1
title: Call a villager by name or talk in a private in-game chat
parent: 162
status: Review
---

# Talking to one villager

Proposed v1 · [#246](https://github.com/KennyG1990/vs-live/issues/246) · Full · Codex builds, the project owner approves and verifies.
Use private single-player worlds and the existing [Player2 and Society Sim path](village-dialogue.md).
Start with a visible local opt-in that explains what may go to a cloud model. Keep AI off until enabled.
When disabled, never intercept normal chat or make model calls. Native interaction can still show local options.

## Start a conversation

| Player action | Expected result |
|---|---|
| Type `Nell` or `Nell!` in local general chat | One nearby Nell acknowledges the call locally and the chat opens with her. No model request for a bare name. |
| Type `Nell, did you save those seeds?` | Open the same chat, show the addressed line and ask that Nell once. |
| Look at a villager and press **Talk** | Raycast at press time using [#243](https://github.com/KennyG1990/vs-live/issues/243). Open an empty focused composer for that person. Offer the same action in the interaction prompt. |
| Two people answer to Nell | Offer a chooser showing visible outfit, distance and direction. Keep the draft unsent until confirmed. Cancel spends nothing. |
| A name occurs inside ordinary speech, a command or another channel | Pass the whole line through untouched. Never forward unrelated chat. |

Match only a whole name or a leading name followed by comma or colon. Trim outer whitespace, normalize Unicode and compare case-insensitively, supporting spaces in names. Try the longest valid name first.
Restrict calls to living, loaded people in the same dimension within 12 blocks. With no match, leave normal chat alone.
Require a clear first-person view for Talk. Offer a rebindable action through the game's controls, proposed key **V** only if free. Never steal a conflicting key or trigger while typing, another dialog owns input or the game lacks focus.
The installed `HudDialogChat` calls `OnSendChatMessage` before dispatch, then records the original input in local history and clears focus. Consume a matched line before dispatch and open the dialog on the following UI tick. Explain that a name call typed in general chat may remain in local input history. Never feed the private composer through general chat.
While opt-in is off, gate the existing automatic heartbeat as well. Once enabled, heartbeat with the registered village ID before any embeddings or chat. Keep the ID on every provider request.
Explicitly test the outgoing chat hook and actual server receipt. If safe interception is unavailable, keep the command route and record the normal-chat test as failed.

## In-game dialog

Adapt [AiLive's shared transcript](https://github.com/KennyG1990/x4_AiLive/blob/2d5919b94fd5cde3e47ffe3a2cc9a383bee5f059/ui/addons/ai_influence_chat/aic_comm.lua#L1-L14)
and [terms above the input](https://github.com/KennyG1990/x4_AiLive/blob/2d5919b94fd5cde3e47ffe3a2cc9a383bee5f059/ui/addons/ai_influence_chat/aic_comm.lua#L529-L552).
Use Vintage Story's native dialog, fonts, controls and materials. The [interactive sketch](../prototypes/village.html) illustrates the flow only.

- Left shows the current person, their visible appearance, known profession, relationship and range. Hide undisclosed history.
- Center shows scrollable speaker-labelled turns, a waiting indicator, an editable draft, character count and Send. Keep the composer visible at the bottom. Enter sends once. Escape closes without sending. Preserve scroll position when reading older messages.
- Right shows player-known topics, work offers, invitations and agreed terms. Choosing a topic fills a draft. Proposals require a separate [agreement](village-membership.md). At narrow widths collapse details into tabs and keep the transcript usable.
- A short in-world response and the expanded panel share one turn, one transcript and one send path. Keep `.villagetalk` compatible. Never echo private text to global chat. Escape, focus loss and close release typing and cursor ownership. Never warp, recapture or refocus Windows automatically.

## Continuity and failure

Bind the session to the world, stable resident and listener, with a unique turn ID. Changing aim never changes the recipient. Limit input to 240 characters and one pending turn. Ignore repeated Enter and late or duplicate results.
Pass prior turns as conversation through the simulation's supported history mechanism. Prove follow-up references resolve. Keep generated claims separate from observations. If the pinned engine lacks this, track the gap before promising continuity. Keep the transcript session-local in v1.
Close or invalidate on world exit, death, disconnect, identity change or excessive distance. Keep unsent text in memory for the same session only. On timeout or offline show the reason and an explicit retry. No automatic billing retries.

## Proof

In a disposable world use real chat and a physical key, duplicate names, a blocked view, a focus switch, a slow reply, a second topic, an unrelated chat line and save/reopen. Record both sides, zero unintended sends and pointer movements, one request per intended turn plus necessary review, and screenshots at two UI scales under `run/village246/chat`. the project owner checks readability and input feel. Developer commands alone cannot pass this flow.
