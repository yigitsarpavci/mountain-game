# Play mode checks

Each file is run in the open Editor: `unity command script run --file Tools/PlayTests/<folder>/<file>.cs --entry <Class>.<Method>`.
The scripts in `devir/` do that for the usual ones.

| Folder | What it answers |
|---|---|
| `Whole` | Does the game work from end to end: rides, menus, pictures of every place, texts in both languages |
| `Speed` | Where a frame's time goes, and the frame rate at the usual places |
| `Map` | Does everything sit in the snow; what the jumps and parks give in the air |
| `Rider` | Clothes, pack and wingsuit on the rider |
| `People` | Do the other skiers move like people |
| `Online` | Is a friend drawn as they are |
