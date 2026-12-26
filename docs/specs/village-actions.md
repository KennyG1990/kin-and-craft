---
id: VILLAGE-ACTIONS-1
title: Let Society Sim select actions the world can actually execute
parent: 162
status: In Progress
---

# From a decision to a physical result

Full v1. the project owner approved isolated movement, eating, crafting and building. the project owner retains independent
verification. No changes to player worlds, installation or credentials. No inference or billing needed.
This extends [work](village-management.md) and keeps [permissions](village-membership.md) authoritative.

## Contract

The server offers an actor only actions it can perform, with the relevant target, costs, duration,
capability requirements and need effects. Keep game-specific details behind the adapter. A portable
engine decides among those options or waits. The adapter maps a returned intent to its original
actor, save, action version, target and context. Reject an unknown or stale selection. Never interpret
model text as an instruction. Missing simulation means wait, visibly, with no substitute decision.

The server owns physical quantities and exact placement. An engine resource representing an
opportunity is a permission to attempt one operation, never a second store of items. Recheck live
authority, prerequisites and current position before each effect. Record the physical result against
the intent before acknowledging it. Resolve with the same token. A repeated callback must not
repeat a change. If the result cannot be reconciled, suspend and explain. Never retry a physical
change to find out whether it happened. Keep this work separate from the dialogue save.

| Opportunity | Game executor and required evidence |
| --- | --- |
| Travel | Offer a reachable destination. Traverse with the real pathfinder and verify actual arrival. A blocked path, lost permission or unloaded site cannot report arrival. |
| Eat | Identify a permitted, edible stack, including its real current nutrition. Consume one unit and account for satiety once. A missing or spoiled stack cancels stale work. |
| Craft | Match an installed recipe and real input and output slots. Demonstrate a grain becoming flour, plus a separate crafting recipe. Reject invalid, changed or missing ingredients and full outputs. |
| Build | Offer a permitted placement from a plan with support, access, materials and clear space. Validate collision and claims, place through normal game rules, debit real supplies and verify the block. Never overwrite an occupied cell. |

Use the same native action and outcome protocol for each capability. Separate a multi-step plan
from its next executable action. Allow needs and obstacles to alter the next choice. Preserve confirmed
progress through interruption. Actor identity must survive reload and a stale entity handle must fail.

## Proof

Keep the isolated editor and game alive while editing. Exercise multiple offers with differing needs,
no valid offer, changed target during travel, repeated completion, unavailable engine, pause and recovery.
Compare authority, inventory, world effects and engine receipts. Separately test saving and reopening
an interrupted task. Record screenshots, server and client state, hashes and failures under run/actions.
A demonstration does not pass delegated village authority, multi-day autonomy or general construction.
