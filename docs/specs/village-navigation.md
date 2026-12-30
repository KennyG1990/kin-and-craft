---
id: VILLAGE-NAV-1
parent: 162
status: Proposed
---

# Getting back to work in a changing world

Full v1. Local travel tests fall under #255. Long-distance simulation and persistent settlement changes are outside this scope and need a spec and independent verification of their own.

**First proof.** A resident accepts a job in an unfamiliar elevated workshop. Record their actual positions. Change the usable entrance and interrupt them. They must find a valid route from where they now stand, reach a usable side and finish once. Rotate or move the workshop without changing the mod. Seal it completely and the same order must stop visibly with its materials intact.

## Local travel

- Derive usable positions from real geometry, body size, support, clearance, reach, hazards and access. Keep candidate standing positions separate from the object being used. A floor directly above a station does not give access to it.
- Use native path search and movement in loaded terrain. Budget searches per tick and per actor. Detect blocked progress and invalidate the affected route. Try another approach before reporting a reason. Distinguish unknown terrain, denied access and no route.
- Recheck the person, assignment, supplies, target and access on arrival. A path callback never counts as completed work. Pause preserves committed progress, releases the physical path and settles the outstanding intent. On return inspect the site again, including changes made while away.
- Exercise steps, slopes, low ceilings, fences, doors with different rights, narrow crossings, safe drops, water, another resident blocking a passage and two jobs competing for the same access point. Test two unrelated player layouts plus a generated layout. Capture tick cost and failure reasons. No teleporting or breaking obstacles to pass a test.

## Beyond loaded terrain

Build a sparse map of observed places and passable connections, with travel time, restrictions and freshness. Route between places, then solve each loaded segment against current blocks. Unknown territory calls for exploration. A stale connection calls for re-observation. Do not load the entire map or assume unknown terrain is walkable.

For now pause at unloaded boundaries. Later, distant travel can advance between verified landmarks with elapsed time and a single authoritative traveller record. Reconcile identity, arrival, changed routes and inventory before returning to physical play. Test unloading, returning from another direction and restoring an earlier save. Never create a second worker or award production from elapsed time.

## Founding a settlement

Independent people can survey water, food, buildable land, access, risks and existing claims. Society Sim chooses among eligible sites. The host proposes paths, storage, shelter and work areas with dependencies. Check that every build stage leaves access for the next one and an exit. Require real deliveries and verified placements. Prove two different terrains, a rejected site and a changed plan without a prebuilt village or player ownership.
