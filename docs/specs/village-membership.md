---
id: VILLAGE-MEMBER-1
title: Recruit through conversation and enforce village authority
parent: 162
status: Review
---

# When a villager joins

Proposed v1 · [#246](https://github.com/KennyG1990/vs-live/issues/246) · Full · Codex builds, the project owner approves and verifies.
See the [terms](../../GLOSSARY.md), [conversation](village-chat.md) and [management panel](village-management.md).
The sample currently selects a nearby willing miller with server operator privilege. It has no agreement check.
That shortcut must be closed before enabling owner controls.

## Rights in the proposed first version

| Relationship to this village | Counts in population | Owner can assign housing | Owner can set work, sleep, station and priorities |
|---|---|---|---|
| Stranger, visitor, applicant or former member | No | No | No |
| Ally or travelling companion only | No | No | No |
| Joined with standard village duties | Yes | Yes | Yes, within accepted duties |
| Hired into the village for specific work | Yes | If included | Within accepted terms and duration |
| Housing-only agreement, if offered | Yes | Yes | No |
| Member of another village | No | No | No |

Standard membership includes a home, hours and work. Show these obligations before joining.
A limited housing agreement is a proposed exception. A personal relationship alone confers no village authority. A visitor can still chat, accept a gift or decline to join.
No owner controls over a stranger via a separate commands menu.

## Agreement flow

1. The server creates a village with a stable ID and an authenticated owner after checking a valid unclaimed location. Prevent duplicate founding and overlapping ownership. A returning owner opens the saved village. A guest cannot claim an existing village. No automatic leader role based on proximity.
2. In chat choose **Invite to live here** or **Offer work**. State the village, duties, housing, food or pay where applicable, hours and duration. Show conflicts, unavailable beds and unmet requirements. The NPC can ask questions, refuse, accept or counter based on needs, prior experience, trust and acceptable terms.
3. The model may express that decision. Only a validated simulation decision and a matching server offer can authorize it. The player reviews exact terms and confirms. Free text such as “I agree” cannot create employment. A counteroffer replaces the earlier terms and needs fresh confirmation.
4. At confirmation recheck issuer, actor, owner, offer revision, expiry, capacity, obligations, resources, prior membership and resident availability. Atomically commit the agreement and any real transfers, then publish a receipt. Show **Joined** and add one row only after success. If interrupted, reconcile by receipt before retry. A duplicate click returns the prior outcome.
5. Resignation, dismissal, transfer, death, dissolution and contract expiry remove the affected rights on the server immediately. Stop queued jobs, settle already completed work once, release beds and work reservations safely and preserve personal inventory and history. Membership changes never erase identity. Never evict housing automatically because a job ended if separate housing rights remain.

## State and enforcement

Use the game's save as the authority for ownership, roster, privileges and physical assignments.
Key agreements by world, village, stable resident and revision. Store the owner's persistent player ID, never a display name or live entity number.
Allow one active village per person in v1. Bind proposals to the initiating player, NPC and exact terms.
Use Society Sim for preferences, decisions and the resulting witnessed events. Keep world IDs and private keys out of model input.

One server authorization check covers UI requests, chat commands, the current `/village` actions, scheduling, deferred jobs and completion. Check the owner, valid agreement and allowed action again before physical consequences. A hidden button is insufficient.
A direct operator command cannot bypass the rule in gameplay. Use an isolated fixture to prepare a legitimate membership for tests.
Require a versioned migration for existing orders. An old save without evidence of membership grants no control. Preserve inventory and pause ambiguous work pending reconciliation. Rewind does not grant future rights.

## Challenge

Recruit one visitor and leave another independent. Verify the second has no row and refuses direct orders. Exercise competing offers, stale confirmation, two clicks, a fake owner, a hidden-button request, full housing, a refusal, a counteroffer and departure mid-shift.
Stop and reopen before and after confirmation. Compare one member, one reservation and one receipt. Revoke during an unloaded interval and verify no catch-up production. Capture request decisions, roster, inventory and before/after saves under `run/village246/membership`. No live world or real economy tests.
