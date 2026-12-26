---
id: VILLAGE-SELF-1
title: Villagers know their own appearance
parent: 162
status: Review
---

# What I look like

Proposed v1 · [#246](https://github.com/KennyG1990/vs-live/issues/246) · Full · Codex builds, the project owner approves and verifies.
The [appearance system](village-appearance.md) already preserves native outfit choices.
`Resident.Capture` currently passes stories and work to [Society Sim](village-dialogue.md) without appearance.

## What counts as evidence

Read synchronized slots and codes from the chosen living entity in this save. Pair them by slot name.
Keep the game's saved choices authoritative. Never reroll for dialogue or create a competing appearance save.
Bind the description to save, stable resident identity and a fingerprint of the ordered slot values, mapping version and current visible layers.
Wait for complete synchronization. Missing, unequal, duplicated or unrecognized slots support no claim about that feature.

| Question | Source | Limit |
|---|---|---|
| What color is your hair? | Hair color plus actual hair or beard elements and reviewed texture swatches | Bald, covered and unknown are different cases. A beard alone says nothing about scalp hair. |
| What do you look like? | Reviewed face, iris, brows, hair, skin tone, facial hair and visible marks | Describe only supported details. A face variant never supplies a birth date, personality or origin. |
| What are you wearing? | Head, face, body layers, waist, arms, hands, footwear and accessories | Resolve disabled elements and obscuring layers. A slot called innkeeper cannot establish a job. |
| Do you like your hair? | A known feature plus the speaker's own preferences or recorded opinion | A compliment is an opinion. Do not promote a player's assertion to a physical fact. |

Maintain a small reviewed vocabulary for installed variants, keyed by game version and slot.
Check real swatches and rendered examples before assigning names such as brown. Raw codes such as
`liver`, `iris-12` and `nothing-w10` are unsuitable dialogue. No inference from a numeric suffix.
An unknown variant omits just that detail. A covered feature may be known to its owner.
A bystander can describe only observed features, or attribute an earlier disclosure to the speaker.

## One path to speech

1. Capture physical facts with the existing witness on the game thread. Include only reviewed short first-person descriptions.
2. Give the current description to the existing Society Sim session after its durable save, alongside current activity. Use actor-scoped, queryable records with appropriate listener visibility. A volatile description must expire with the turn. Confirm the pinned engine supports the chosen domain and identities before use.
3. Use native retrieval, ranking, spoken compilation and support review for each answer. Test eligibility for both keyword and semantic retrieval. Never add a second prompt or send raw slots, internal IDs or the whole character sheet to Player2.
4. Repeat the identity, range, activity and appearance check before each model call and on display. Suppress a stale reply. On reload or rewind rebuild from the restored entity. Store an enduring preference only when it has its own legitimate source.

## Challenge

Use two same-named villagers with different verified hair colors and one face covering.
Ask each about hair and clothing, compliment one with the wrong color, ask a witness about hidden hair, then change headwear during a slow reply.
An uncovered brown-haired speaker with an established preference can say “I like my brown hair.”
The other speaker must not inherit it. Prove the chosen fact reached the compiled options, survive Stop and Play, and verify an unknown modded variant and a missing database fail safely. Compare saved slots before and after.
Retain sanitized facts, selections, rendered views and outcomes under `run/village246/self`. No direct game actions from text.
