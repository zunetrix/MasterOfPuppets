

## Movement Coordinate System in Final Fantasy XIV

The movement system in Final Fantasy XIV is based on a 3D Cartesian coordinate system, combined with a facing (rotation) value expressed in radians.

---

## World Axes (Top View)

```
           North (-Z)
               ↑
               |
West (-X) ←----+----→ East (+X)
               |
               ↓
           South (+Z)
```

* X increases to the **right (East)**
* Z increases **downward (South)**

---

## Facing = North (π radians)

```
           Forward (-Z)
               ↑
               |
Left (-X)  ←---+---→  Right (+X)
               |
               ↓
           Backward (+Z)
```

* Right → +X
* Left → -X
* Forward → -Z
* Backward → +Z

---

## Facing = South (0 radians)

```
           Backward (-Z)
               ↑
               |
Right (-X) ←---+---→ Left (+X)
               |
               ↓
           Forward (+Z)
```

* Left → +X
* Right → -X
* Forward → +Z
* Backward → -Z

---

## Y Axis (Vertical)

```
        Up (+Y)
          ↑
          |
          ● (character)
          |
          ↓
        Down (-Y)
```

* Up → +Y
* Down → -Y

---

## Facing (Rotation)

* `0` radians → facing **South**
* Rotation increases **counterclockwise**
* Rotation decreases **clockwise**

```
             π (North)
               ↑
               |
 -π/2 (West) ← + → +π/2 (East)
               |
               ↓
             0 (South)
```

Facing is represented in radians:

- South → 0
- North → π (≈ 3.14159)
- East → +π/2 (≈ 1.5708)
- West → -π/2 (≈ -1.5708)

Notes:
- Rotation increases counterclockwise
- Rotation decreases clockwise
- The angle of `/mopmove`, `/mopmoverelativeto` and formations is this one, in degrees (0 = South, 90 = East)
- `/mopfaceabs` and `/mop faceabs` take a compass angle instead (0 = North, 90 = East): only North and South differ

---

## Notes

* The coordinate system is **world-aligned** (not camera-based).
* Movement directions depend on the current facing.
* Y axis is independent from X/Z movement.

---

## `/moppath`: a whole path in one command

```text
/moppath "Character Name"|target|ftarget [speed=N] [loop] [face] [turn] "X Z [angle]" "X Z [angle]" ...
/moppath "Character Name"|target|ftarget [speed=N] [loop] [face] [turn] formation="Name" [stride=N] [backward]
```

* `MovementPath` holds the points and gives the position at a time; `PathFollower` steers after it; `MovementEngine` applies it. The first two know nothing about the game and are covered by `MovementPathTests`.
* The character follows a point that moves along the path by the clock, at a constant speed. Delays are caught up instead of adding up, so characters that start together stay in step.
* The origin is read every frame: the path goes along with a leader that moves.
* `PathCommand` reads the arguments; `PathCommandResolver` finds the origin and, with `formation=`, the points of the saved formation for this character. Point 1 is always the origin, because the path goes around it. This is not as in `/mopformationgoto`, where a named character that has a point of its own stands on that point.
* With `turn` the path turns with the origin from where it faced at the start. The turn is smoothed over 0.2s, so a sudden one does not send everyone across the path.
* Speeds between walking (2.4) and running (6) use a partial movement input. If the game ignored its strength, the follower would alternate between walking and running around the right position.
* With the walk setting on, the path goes at walking pace, even when it is turned on midway. `WalkOverride` keeps the user's setting apart from what a move applies.
* The command lasts as long as the path. With `loop` it only ends when the macro or the movement is stopped, so the macro runs in the loop queue, like one with `/moploop`.

In Generate Commands, **Draw path** makes a route from nothing: `RouteDrawing` keeps the strokes (a freehand one is reduced to the points its form needs, 100 at most) and spreads the characters evenly along the closed path, and `RouteWorldDrawer` handles the mouse and the drawing. **Edit in the world** (`RouteWorldEditor`) changes the points of any route.

The eye button of the macro editor turns on `PathPreview`: it resolves the `/moppath` lines of the macro being edited, saved or not, with the same `PathCommandResolver`, and draws the routes with a marker per character. When the origin is not there, the paths are shown around the local character. `target` and `ftarget` are those of this client, the walk setting is ignored, and `turn` has no effect in the preview. With more than one `/moppath` in a command, the marker goes through them in order; `/mopwait` and the way between two paths are not shown, and `/mopif` conditions are not checked, so nothing after the first one with `loop` is drawn.

`MacroPathConverter` (the "Convert to path" button of the macro editor) turns `/mopmoverelativeto` + `/mopwait` loops into this command, at the pace the waits and the global delay gave them. Commands with anything else in them are left alone. `/mopmoverelativeto` itself did not change.
