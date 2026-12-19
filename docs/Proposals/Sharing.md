# Shares and `var` Returns

Status: spike (`spike/ref`). Records the decisions from the design discussion of 2026-12-18.

Axl has values by default. There are exactly two ways to reach a value somewhere else:

| | Share `&T` | `var` return |
|---|---|---|
| Kind | first-class reference | second-class reference |
| Can be stored, returned, passed on | yes | no, it lives for one expression |
| Promise | "we share this, the receiver may keep sharing it" | "here is a place inside me, write to it now" |
| Created by | `&place`, `&T(...)` | `fun ...: var T` |

`mut` parameters are removed. `mut fun` stays and means one thing: it changes `self`.

Vocabulary: a first-class reference is a value of its own and can go anywhere a value goes.
A second-class reference can only be used in the expression that produced it, so it can never outlive what it points into.

---

## 1. Shares

```
let a = &Thing(1);      // create and share
let b = a;              // b and a share the same Thing
b.Field = 2;
Print("{a.Field}");     // 2

var item = Item(1);
let v = &item.Value;    // share a place: item is now shared
```

* `&T` is "a `T`, shared among many consumers". It is structured like `T`, nothing more.
* Fields are always writable through a share. (This is the Convention "shared and mutable is a class" made mechanical.)
* Only mutable places can be shared: `&` on a `let`, a temporary or a read-only place is `CannotTakeReference`.

### Shared structs

A `shared struct` (currently spelled `refonly struct` in the spike) cannot be named without `&`. Classes are replaced by it.

```
shared struct MutList[T] { ... }

let l = &MutList[I32]();     // ok
let m: MutList[I32] = ...;   // error: RefOnlyWithoutRef
```

Motivation: a class *is* a struct that is always shared. Saying so removes a concept ("Removing things is progress"), and `&MutList` puts the sharing where it matters ("shared things look shared"), without cluttering the code around it.

### Implicit boxing

Every local that is ever shared lives on the heap (Go-style). A field share boxes the root: `&item.Value` boxes `item`. A later MIR pass may remove boxes that never escape.

This is invisible on purpose: the box never changes semantics. `item` is still copied by `let x = item`, and the sharing is already visible through the `&`. Axl gives up control and performance here in exchange for simplicity. The boxing decision is a local prewalk over one bound body; this is only possible because of the locality rule below.

### Locality rule

`&` may only be applied to:

* a place rooted in a local of the current function (fields included: `&item.Value`), or
* a place that is already behind a share (`&a.Field` where `a: &Thing`).

Never to `self`, a parameter, a `var` return or a buffer element.

Motivation 1, sharing that cannot be seen. `r` looks like a plain value, but another function's body shared it:

```
var r = Thing(1);
let s = r.Self();
s.Item = 5;
PrintLine("{r.Item}");          // 5, but nothing here says "share"

struct Thing {
    Item: I32; init;
    mut fun Self(): &Thing = &self;   // error under the locality rule
}
```

Motivation 2, a share into a dead frame that no prewalk can find:

```
let nope = WeirdEscape();
Print("{nope.Item}");

fun WeirdEscape(): &Thing {
    var t = Thing(1);
    return t.Self();            // t would have to be boxed, but only Self's body knows
}
```

Bodies are lowered on their own (LSP diagnostics rely on it), so the lowerer of `WeirdEscape` cannot look into `Self`. Go solves this with interprocedural escape analysis; Rust puts lifetimes into signatures. Axl removes the possibility instead.

Motivation 3, stale shares into buffers. Go's well-known trap:

```go
p := &s[0]
s = append(s, x)   // may reallocate: p silently points into the old array
```

With the GC this never crashes; writes just disappear into a dead buffer. That is the worst kind of failure ("loudly if you must"). Forbidding `&` on buffer elements and `var` returns removes the problem without a runtime check like `@_BufferDie`.

Result: every local that becomes shared has a visible `&` on its name in its own function.

### No double shares

A written `&&T` and `&` on a place whose type already is `&T` are errors. Sharing something twice has no meaning beyond "share".
The rare real case, a shared slot whose share can be swapped, is clearer with a wrapper that names it:

```
shared struct Cell[T] { Value: T; init; }
let current = &Cell(&Scene(...));
current.Value = &Scene(...);       // everyone holding `current` sees the new scene
```

Generic substitution may still produce `&&T` (`fun Keep[T](...)` with `T = &Thing`). It is **not collapsed** into `&T`. C++ collapses references this way, but then one generic body behaves differently depending on `T`, which breaks "know what's going on".

### Shares inside structs

A plain `struct` may not contain `&` anywhere in a written field type, type arguments included. Such a struct must be a `shared struct`.

```
struct Evil { Wrap: &Thing; init; }          // error: must be a shared struct
struct Evil2 { Wrap: Maybe[&Thing]; init; }  // error as well

let a = Evil(&Thing(1));
let b = a;               // looks like a copy...
b.Wrap.Field = 2;        // ...but a sees it, through a `let`
```

Known gap, accepted: type parameters. `struct Pair[T] { A: T; B: T; }` with `Pair[&Thing]` shares. The sharing is still written somewhere (`Pair[&Thing]` or `Pair(&Thing(1), ...)`), but the author of a generic body cannot know `T` is shared:

```
fun Snapshot[T](items: &MutList[T]): List[T] = items.ToList();
// with T = &Thing the "snapshot" shares every Thing
```

Immutability is shallow (Zen). A `T: Value` constraint could close this once traits exist.

Sharing is only observable through mutation, so immutable shared data is a value. Internal buffers that are frozen can therefore be held by plain structs: `List[T]` and `String` holding a `FrozenBuffer[T]` (plan) instead of `&_UnsafeMutBuffer[T]` is honest, not a hack.

---

## 2. `var` returns

A fun can return a place instead of a value. It reads "returns a variable of type `T`", the same word as `var` locals.

```
shared struct MutList[T] {
    fun [](index: I32): var T = @_BufferAt(_buffer, index);
}

list[i] = 3;
list[i].X += 1;          // in place, no copy back
list[i].Bump();          // receiver of a `mut fun`
```

* The result is a writable place (`MutPlace`). It can be assigned to, compound-assigned, chained through fields and used as the receiver of a `mut fun`.
* It cannot be shared (`&list[i]` is an error, see locality rule) and cannot be stored. It lives for one expression.
* No marker at the return site (`return var x` is not needed): the return type says it.
* Subscripts are plain operator funs: `fun [](index: I32)`, like `fun +`. Overloading by arity covers `grid[x, y]`.

### Rule: the place must be behind a share reachable from `self`

The `PlacePath` of the returned place must go through a `&` reachable from `self` (like `_buffer` above). Through a share a place is always writable, so the writability of the result does not depend on the receiver, and the fun does not need to be a `mut fun`.

Motivation, the case this leaves out: a place in `self`'s own storage.

```
struct Vec3 {
    X: F64; Y: F64; Z: F64;
    fun [](i: I32): var F64 = ...;   // not allowed (yet)
}
var v = Vec3(...);  v[0] = 1;   // should work
let w = Vec3(...);  w[0] = 1;   // should fail, but reading w[0] should work
```

Here the result would have to be writable exactly when the receiver is ("mutability polymorphism"). Rust needs two traits for it (`Index`/`IndexMut`), C++ overloads `operator[]` on `const` or uses C++23 "deducing this". Not needed for any current type; can be added later without breaking code ("Now never promises what later can't remove").

Careful with read-only collections: `List[T]`'s buffer is behind a share too, so a `var T` subscript would be writable even through a `let`. `List` declares `fun [](index: I32): T`.

### Why keep in-place mutation at all

Mutating a struct inside a collection is common: grids, particles, `points[i].X += dx`. C# shows what happens without it: `list[i].X = 1` on a `List<Struct>` is error CS1612, one of the reasons C# added ref returns and `CollectionsMarshal.AsSpan`.

The alternative considered: Swift-style get/set subscripts that copy back (`var t = list.get(i); t.X = 1; list.set(i, t)`). Simple and pointer-free, but `var` returns already exist, are second-class, and with the rule above they cannot go stale or escape.

---

## 3. `mut fun` and `self`

`mut fun` stays: it changes `self`. Inside it `self` is like an `inout` parameter, so `self = Thing(...)` is allowed (as in init delegation). No `self.*` needed. `&self` is not allowed (locality rule).

---

## 4. No `mut` parameters

`mut` parameters are removed, including the call-site `mut` argument.

Motivation 1, they were barely used. Outside the tests of the feature itself, the only use was `Swap[T](mut a: T, mut b: T)` in `Programs/GameOfLife.taxl`. Every other use has a better spelling:

```
Normalize(mut v);         →  v = Normalize(v);         // the assignment is visible
Bump(mut list.At(i));     →  list[i].Bump();           // mut fun + var return
Swap(mut old, mut new);   →  (old, new) = (new, old);  // once tuples exist
```

Motivation 2, a share is not a replacement. `mut` gave mutation rights for one value for one call; `&` shares for good:

```
var v = Vec(3, 4);
Normalize(&v);   // the callee may have kept the share
v.X = 10;        // can someone else observe this now? From here, nobody knows.
```

Motivation 3, `mut` was the wrong word. In value semantics values never change, only places do. `mut` is an adjective about a value; `var` (locals, returns) names the place.

Motivation 4, it simplifies `var` returns. Without `mut` parameters a `var` return can only be rooted in `self`. That makes it an accessor, and the escape check shrinks to "behind a share reachable from `self`".

The lowering machinery for passing a place stays: `mut fun` passes `self` that way.

---

## 5. Properties

* Stored property = a field.
* Computed, read-only = a parameterless fun.
* Computed place (`list.Last = 3`) = a parameterless fun with a `var` return. For a place, setting and mutating in place are the same operation, so there is never a second body.
* Setters with logic (validation, `didSet`) are left out on purpose: `obj.X = 1` running arbitrary code breaks "know what's going on". Use an internal `_field` and a method.

---

## Open

* Explicit deref `a.*` for shares of plain structs, disallowed for shared structs (NOTES).
* How a shared struct hands out its own share (`return self` with return type `&T`?).
* Mut exclusivity: still deferred (`list[0] = Grow(list)`-shaped cases).
* Writability relayed from the receiver for `var` returns into `self`'s own storage (`Vec3`).
* `FrozenBuffer[T]` for `List`/`String`.
* Escape-removal pass for boxes in MIR.
* Internal names: the compiler says `Ref` (`RefTypeSymbol`, `BoundPlaceRef`); user-facing text (diagnostics, hover) should say "share".
