# Animals

An animal breeder looks after the animals of your village. They catch young ones in the wild, and keep them fed.

## Get one

An animal breeder comes to be hired like [anybody else](first-evening.md), or because of a notice on a
[hiring board](hiring-board.md). They need a bed.

A [camp](camps.md) with an animal breeder builds a pen by itself, once everybody there has a bed in a house. All of it is made
by hand: a fence and a gate of rough wood, a long trough, and a chest for the hay.

## Make a pen in your own village

1. Put up a fence that no animal gets over, with a gate. Seven blocks by seven are enough for a small herd.
2. Put a large trough in the middle, not at the fence. From a trough at the fence an animal could climb out.
3. Put a chest for the hay outside, not far from the trough.
4. Shut the gate. The breeder opens it and shuts it again. When it stands open all the same, because you forgot it, somebody of the village goes and shuts it.

They find the trough and the chest by themselves.

## What they do

- **Feeding.** They carry dry grass from the chest into the trough until it is full. When the chest has none left they cut
  grass around the village.
- **Catching.** When the pen has room for more, they walk up to a young wild animal near the village with a crate, carry it home and
  let it out beside the trough. A young one can get away, just as from a trap of your own. Then they try again.
- **One herd.** They stop at two females and a male of one kind. More young ones are born in the pen when the animals are grown
  up and fed. Those are tamer than their parents.
- **No more than ten.** When ten animals live in the pen nobody fills the trough any more, and without hay they have no young.
  They do not starve. Take some out or slaughter them, or leave that to a butcher, and it goes on.

They catch what eats dry grass and is not too big for a crate: young deer, sheep, goats and others. Which ones, and how
often it works, is what the game says about its large trap. They leave animals alone that belong to somebody: those in a pen,
those that were born in one, and those that a player let out of a trap. They do not go near a wolf or a bear for one.

## A butcher

A butcher takes the animals that the herd can spare. In your own village they need one chest: put a knife into it and leave four slots
free. They choose a chest by themselves and put everything into it that the animal gives: meat, hide, fat and bones. When the raw meat is gone
they take the next animal.

- **The herd goes on.** One male and two females of each kind stay for good. Of the others the males go first, and the heaviest one.
- **What they leave alone.** Young ones, females that will have young, and every animal that belongs to a player, such as one for riding.
- **Only out of the pen.** They take what lives in the pen of your animal breeder, and no animal that stands anywhere else. Keep the ones that
  you want for yourself in a pen of their own.

In a [camp](camps.md) a butcher takes one when there is too little to eat, or when the pen is full. They also hunt for the camp. The meat goes
to where it keeps longest, best into a cellar. When their knife is worn out they make one of flint. In a camp without a butcher the cook
does this.

## Guard wolves

A village with a [guard](guards.md) can have tame wolves. The breeder takes in a wild wolf pup that has lost its mother: no grown wolf
is within 24 blocks of it. That is so after your guards have killed its parents. They need no pen for it, only their trough and their
chest.

- **Growing up.** The pup runs after the breeder. After two weeks it is a grown wolf.
- **Guarding.** A grown one goes with a guard, and each guard has one before somebody has two. It attacks what guards attack, and counts
  as one guard more. So a guard with a wolf stands up to a black bear, which one guard alone runs from.
- **Whom it bites.** No villager, no livestock and no wild animal that hunts nobody. A player only when the
  [guards go for them](guards.md#players-who-hurt-villagers) too.
- **Young ones.** They take in one female and one male. Those two have pups until there is a wolf for each guard, one for each
  home that would like one, and one more.
- **Wounds.** A badly hurt one runs from the fight, and stays out of the next ones until it is nearly well. That takes about a quarter of a day. A
  bear can still kill one.

They find their own food. You can pet them and lead them on a rope. They belong to the village, and stay with it.

### A wolf for company

When every guard has a wolf, the next ones live with somebody in the village: first with families that have children, then with people who
are good with animals. One for each home, and none where somebody cannot bear animals. Whoever lives alone has to like animals.

- It goes along when they go to work, and stays near the house while they sleep. Nobody opens a door for it.
- It has a name. They tell you about it when you talk to them.
- When a guard needs a wolf again, one of these goes with the guard.
- A village has at most eight wolves, or one for each guard and one more when that is more.

### A wolf of your own

Ask the breeder "Could I have one of your wolves?" The founder can do that, and players whose [rank](ranks.md) allows it. The village
gives one away that it can do without: each guard keeps one, and a pair stays.

- It follows you. Right click it and it sits down and waits, and once more and it comes along again. It listens to nobody else.
- It attacks what is dangerous within 12 blocks of you: monsters, wolves, bears and hyenas. It never attacks people, not even
  somebody who hits it.
- It is still yours after a restart of the server.

## Good to know

- Deer sleep from ten in the morning until six in the evening. They eat after that.
- Wild animals run from you, but not from villagers. Stay away from the breeder while they try to catch one.
- Deer have young in this mod. In the game without it they do not.

## What does not work yet

- Animals that eat something else, such as chickens.
- Milk, eggs, wool and meat. Nobody takes anything from the animals.
- Children do not play with a wolf yet, and nobody is sad when it dies.
- A second pen for another kind.

## Check it

```powershell
python -B tests/live/breeder.py <folder with SocietySim.Cli.dll>
python -B tests/live/breeder.py <folder with SocietySim.Cli.dll> catch
python -B tests/live/pen.py <folder with SocietySim.Cli.dll>
python -B tests/live/pack.py <folder with SocietySim.Cli.dll>
```

Each starts a server on this computer. In the first an animal breeder fills a trough, and again when the deer have eaten. In the
second they catch two females and a male for an empty pen. In the third a camp builds the pen itself.
In the fourth a guard and a tame wolf fight a bear, and the breeder raises a wolf pup.
