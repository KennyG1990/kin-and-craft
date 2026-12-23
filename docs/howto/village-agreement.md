# Try a village agreement

This is the isolated development sample for [membership](../specs/village-membership.md).
Use a disposable private single-player fixture with the local Society Sim host, the Villagers
sample, a resident and an available two-block bed. The test server checks the world against
`VSLIVE_TEST_WORLD`. Player2 can stay off. No invitation sends anything to a cloud model.

1. Stand on unclaimed ground and enter `/villagepact found Oak`. The current trial allows one village per save.
2. Look at the head of the bed from within five blocks and use `/villagepact bed`. Selection creates no reservation.
3. Stand within twelve blocks of Orin. Enter `.villagechat Orin` and choose **Discuss village terms**.
   With Player2 already enabled, use **Village** in the conversation window.
4. Choose **Live and work here** or **Live here without work**. To try somebody out, choose a shift of eight hours or
   one day with rest. Gardeners, weavers and carpenters only take shifts so far. The resident can refuse.
   A counteroffer requires a fresh proposal. Closing the window makes no agreement.
5. Check the village, bed, exchange and hours before choosing **Confirm**. Somebody who lives here stays until you
   end it or they die, and keeps their bed and workplace. No wages or meals change hands. The proposal itself
   expires after two real minutes or when the world closes.
6. Enter `/villagepact roster`. A confirmed member appears once. For a milling agreement,
   aim at an accessible manual quern and enter `/village send`. With millable grain on the
   hotbar use `/village load`. Inspect both slots with `/village stock`. A housing-only agreement
   must refuse these work controls.

The server also accepts `/villagepact offer <resident-id> mill stay`, or `day` for one day, or neither for a shift, then
`/villagepact review <ticket>` and `/villagepact confirm <ticket>`. Keep the returned ticket
for `/villagepact end <ticket>`. The private UI currently has no dismissal control or receipt
lookup. Ending a job leaves its supplies in place. Rehiring requires a fresh order.

The implementation has a single pending offer per settlement. A new offer supersedes the old
one. A selected bed and unconfirmed proposal are temporary. The current server saves the roster,
bed reservation, agreement terms and receipt together. The membership restrictions supersede the
earlier unrestricted operator setup in the [mill walkthrough](../specs/village-work.md).
