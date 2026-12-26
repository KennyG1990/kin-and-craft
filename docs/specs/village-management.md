---
id: VILLAGE-WORK-1
title: Manage homes, shifts, priorities and recurring village work
parent: 162
status: Review
---

# Running the village

Proposed v1 · [#246](https://github.com/KennyG1990/vs-live/issues/246) · Full · Codex builds, the project owner approves and verifies.
A village owner opens **Village** in the game. The panel lists every current [member](village-membership.md) once, including absent members. Exclude independent people from the roster, work queue and population count. Visiting NPCs remain free to run their own lives.
A non-owner has no management route. Show the active village and population. Never count a queued invitation as an arrival.

## The owner's views

| View | What the owner can do |
|---|---|
| People | Search and sort by name, job, availability, current task, needs or blockage. Identify namesakes by portrait, role and home. Inspect skill, interest, current agreement, workload and last known location. Distinguish off shift, away, resting, waiting, unavailable and blocked. |
| Priorities | One row per member and a column per work category. Use **1 urgent**, **2 high**, **3 normal**, **4 low**, **Off**. Show skill and enthusiasm separately. Locked cells explain the missing right or qualification. Keyboard selection and undo of uncommitted edits are required. |
| Schedule | Edit a 24-hour local day by dragging or keyboard, with Sleep, Work, Free and Anything. Support a shift crossing midnight, copy a schedule to eligible people and preview conflicts. Refuse gaps, overlaps or hours outside terms. |
| Home and work | Pick an available bed or room, a reachable workplace, allowed collection zone, input storage and destination in the world. Highlight the target and path. Show existing reservations and a reason for failed assignments. Never silently take another person's bed. |
| Orders | Assign a one-off job or recurring duty to one worker or a qualified pool. Show quantity, destination, deadline, repetition, progress, blockers and cancellation. For a blocked job allow changing the station or inputs without duplicating the order. |

Each edit shows an unsaved state. **Apply** sends a revisioned change set to the server.
Show committed values only after acknowledgment. A conflicting change preserves the draft for comparison and requires fresh confirmation. Validate all selected people on a bulk edit before applying any part of it.
Closing discards no accepted state. Avoid taking over the Windows cursor when leaving the panel.

## How work happens

1. The game supplies clock, people, agreements, actual recipes, paths, inventory and station availability. Society Sim evaluates eligible choices and personal needs. The game executes one validated intent at a time. A language model cannot write to a block or inventory.
2. Filter out forbidden duties, **Off**, conflicting shifts and unreachable or unsafe jobs. Hunger, exhaustion and emergencies can interrupt a shift. Record why an order paused. Resume only after the need and permissions are rechecked.
3. Among feasible jobs prefer the highest priority, then an explicit assignment, longest wait and a stable tie-break. Use interests and competence to select between equivalent eligible workers. For **Anything**, let the simulation balance optional work and personal plans. Nobody performs a disallowed job because they have spare time.
4. Reserve the order, inputs, workplace and output space before travel. Recheck permissions, paths, stock and tools on arrival. An unavailable station produces a visible reason and bounded retry, never a tight loop. One server receipt per result reconciles work and simulation memory before another attempt.
5. Save pending progress and deadlines. Unloaded entities stay on the roster. In v1 pause physical jobs while the necessary chunks are unavailable. Reconcile before resuming. Sleep, repeated orders and missed deadlines never produce items from elapsed time alone.

## First end-to-end examples

- **Mill** · Hire Orin, give him bed B, set a morning shift and milling priority 1. Assign an unpowered quern. One spelt grain yields one flour via the [existing shift](village-work.md). Nell cannot reserve the same quern at the same time.
- **Wood** · Each morning gather permitted loose wood in the marked area until the store holds 12. Count stock plus reservations. Stop at the target. A player removing the last resource mid-trip causes a new search. No automatic tree cutting or use of private storage.
- **Food** · Harvest ripe permitted food into a pantry up to a requested minimum. Respect seasons, spoilage, carrying capacity and reserved seed. When nothing is ready, show that reason and try the next eligible duty.
- **Routine** · Deliver supplies or tend a garden once per village day. Deduplicate by order and calendar occurrence across save, unload and clock changes. A delayed acknowledgment never repeats delivery.

## Challenge

Run the default UI journey with a village owner, two workers, a visitor and a second unauthorized requester in an isolated fixture. Change priorities, sleep hours and a bed. Fail a blocked route, a full store, an invalid lease and an overlapping reservation. Let a need interrupt the shift. Revoke access during travel. Save, reopen and compare quantities, owners, schedules and receipts. Test a long roster and narrow display. Keep rendered captures and game evidence in `run/village246/work`. Real input and independent acceptance are required.
