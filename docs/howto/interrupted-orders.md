# Interrupted orders

Closing the game, a break, a blocked path or a full chest can interrupt any of the six trades.
The villager then picks the order up again by themselves. See
[#155](https://github.com/KennyG1990/kin-and-craft/issues/155).

## What the villager does

1. They remember the order, its stage and its places. This is saved with them, together with
   the goods they carry.
2. They compare that with Society Sim. A step that was finished counts. One that was not
   finished is refused and done again.
3. They walk back to the place of that step and go on.
4. When it fails again they wait 5, 10, 20, 40 and 60 seconds. Getting further starts the
   waiting over.
5. When that does not help, they put the goods back in a chest and end the order. Their
   activity says why, and they can take the next order. The same happens when the work
   agreement ends or the order was changed elsewhere.

A break is never counted as a failure, and it ends when the work agreement does. They wait without
giving up while the player who gave the order is away and while Society Sim does not answer. When no chest has room they keep the goods and
try again every minute.

Some goods cannot wait. When a villager comes back too late, they clear their station, put everything back and end the
order at once:

| What happened | What is left |
| --- | --- |
| The bread burned, or the oven went cold | The burnt bread or the dough, in a chest |
| The copper went cold in the crucible, in the forge or on the anvil | 20 copper bits, as from a chisel. The smith melts them in a later order |

A smith keeps a complete set of tools for the next order. Goods that are inside a station when
an order ends, such as a crucible over a dead fire, stay there.

## Check it

`recovery <trade> <resume|even|odd>` in `tests/Transport.csproj` interrupts every step of a trade in
the real Society Sim. `ordernote` checks what is saved and how long they wait. Neither needs the game.

In the game, with the published stable editor in `VS_EDITOR_HOME`:

```
python -B tests/live/recovery.py run/local-01/engine forest
python -B tests/live/recovery.py run/local-01/engine smithy
```

`forest` closes the game while timber is being delivered, then takes the tree away during the next
order. `smithy` closes the game while copper melts and again at the anvil.
