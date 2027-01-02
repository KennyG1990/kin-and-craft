# Farmers and their fields

A farmer grows what your village eats. They sow, bring in what is ripe, and keep the seeds for the next time.

## In your own village

1. Dig the beds with a hoe, close to water. Leave a path beside each of them: nobody walks over a bed.
2. Put a chest within 12 blocks of the beds, with seeds in it. Any kind will do: turnip, carrot, onion, parsnip, cabbage, fennel,
   spelt, rye, rice, amaranth, sunflower, flax or peanut.
3. Hire a farmer, like [anybody else](first-evening.md), or ask for one on a [hiring board](hiring-board.md).

The farmer chooses one of the beds as their field, and looks after all beds up to 12 blocks around it. The harvest goes into the same
chest, with the new seeds. Leave at least two slots free. With two farmers each bed belongs to the one whose field is closer.

- They only sow what still gets ripe before the frost, or before it becomes too hot for that plant.
- They choose for each bed what the soil has most for. So grain and flax take turns, and the soil gets time to rest.
- Two seeds of each kind stay in the chest, when there are more than a few.
- Beds that they may not use, such as those of a neighbour, they leave alone. So does everybody else.
- When there are no seeds in the chest, or no room for the harvest, they say so. When you take the chest or their bed away they look
  for another one.
- Pumpkins, soybeans, pineapples and cassava they do not know yet. Nor do they water the beds: rain or water close by does that.

## In a camp

A [camp](camps.md) with a farmer lays out a field by itself, once everybody there has a bed in a house: 16 to 24 beds behind a fence,
with paths between them. More of them follow when one harvest does not last until the next. They have seeds of one kind of grain with them, not the same one in every camp, and of flax. The farmer also looks
after the vegetable garden. While a farmer is up and about, nobody else works in the beds.

One plant of ripe grain is worth about as much as one person eats in nine days, once it is cooked. It stays good for a long time,
so it is what they eat in winter. When there is no meat for a stew they make porridge of it, with a vegetable or mushrooms when they have some.

## Trying it in the game

```
python -B tests/live/farmer.py <folder with SocietySim.Cli.dll> own
python -B tests/live/farmer.py <folder with SocietySim.Cli.dll> <folder of a saved camp>
```

In the first a player hires a farmer, who sows ten beds, brings in what is ripe and leaves the beds of a neighbour alone. In the second a camp
lays out a field, and porridge comes of its grain.
