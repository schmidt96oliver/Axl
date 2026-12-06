# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* fix: Completion on lhs after `is`
  * Lookupoptions in `ResolveProbe` dont adjust to being a possible lhs
  * Lookupoptions a flag; probe: combine lhs with normal
  * General diagnostic `WrongKind`
  * different name? SymbolKind?
  * `Callabe = Fun | Type | Variant` Any = `...`

* refactor Binder: single `BinderMembers(IEnumable<MemberDeclSyntax>)`, add `MemberDeclSyntax` use from everywhere

* refactor: Remove LocalId and BlockId
  * MirPrinter counts itself
  * Monomorphizer needs care `Instance(MirFun, TypeMap, LocalDef -> LocalDef, Block -> Block)`
  * Allow steady names for blocks and locals

* feat Janitor: Fold constant `switchenum` and run after ConstEval

* Review: `TerminateWithPattern` and `TerminateWithCondition`
* test: `is` in if, while, &&, || and as variable
* test: NotAVariant, PatternTypeMismatch


* later: Offer intrinsic `@_Intrinsic fun _RawValue(): I32` on any enum

* Payloads
  * Struct Layout check 

# Questions / Little ones

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

* ?? Move infinite instantiation check to monomorphizer

# Milestones

* Enums without payloads
  * `x is Variant` check
  * exhaustive switch, switch mir terminator
  * `.Variant` target-typed shorthand
  * Use for `IoError` and `Never`
* Enums with single anonymous payload `Thing(String)`
  * `x is Variant v` with v narrowed to type
  * Generics
  * Use for `Maybe[T], Result[T, Error]`
  * Patterns might benefit from definite assignment analysis
  * `T?` sugar for `Option[T]`
  * Switch guards
* Moving on: Tuples and tuple enum variants ....

# Loose Ends

* Mut exclusivity check

# Corpus holes

Operators

* [ ] `==` is opt-in: `P(1) == P(1)` on a struct/class without declared `==` gives `UndefinedOperator`
* [ ] Positive `+=` test with a user-defined `+`
* [ ] Evaluation order of user-defined operators
* [ ] Operator on a generic struct

Classes

* [ ] Generic class at runtime (only `MutList` uses one)
* [ ] Custom class `init(...)` body
* [ ] Definite-initialization checks in class inits
* [x] Class `self` is read-only (`self = Ref()` inside a class init)
* [ ] Static funs on classes
* [ ] Consts on classes
* [ ] `Box[Ref]` copy semantics (copying the struct shares the reference)

`_` visibility

* [ ] Base's `_` names invisible without `//@internals-visible`: `"x"._utf8` gives `UndefinedMember`
* [ ] Same for `_Vm.BufferNew`: gives `UndefinedName`
* [ ] `@_Intrinsic` in user code gives `UnknownAnnotation`
* [ ] Members inherit internal-ness from their owner

Target typing (negative rules)

* [ ] Values never adapt: `let x = 1; let y: I64 = x;`
* [ ] Right-hand side only: `1 + a` with `a: I64` stays an error
* [ ] Right-hand side only: `let x: I64 = 1 + 2` stays an error
* [ ] `-(1)` and `--1` are not target-typed
* [ ] Pin the deferred gap `Set(Box[I64](1), 2)` so it goes red when implemented

Scoping

* [ ] Use before declaration in the same scope
* [ ] Block locals invisible after the block
* [ ] `let b = b;` at top level
* [ ] Is a `for` variable assignable?
* [ ] Priority between a script-declared `F` and a `using`-imported `F`
* [ ] Positive run test: ancestor-namespace members are visible (only the lint is tested)

Loops

* [ ] `break`/`continue` in nested loops (only affects the inner loop)
* [ ] `continue` inside `while`
* [ ] Empty range
* [ ] Reversed range (`for (i in 5..1)`)
* [ ] Plain `while` run test (only Fibonacci today)

BaseLib API with no corpus use

* [ ] `AddWrapped`, `SubWrapped`, `MulWrapped` (I32 and I64)
* [ ] `Unreachable()`
* [ ] `MutList.RemoveAt`
* [x] `MutList(capacity = n)`
* [ ] `MutList.At` out of bounds
* [ ] `String.Length()` (bytes vs. characters for `"ä"`)
* [ ] `String ==` with different lengths and empty strings
* [ ] `Io.File`: `StdOut.WriteString`
* [ ] `Io.File`: `ReadString` on the empty test StdIn
* [ ] U8 `==`, `ToString`, `Min`/`Max`
* [ ] I64 `div 0` and `mod 0`
* [ ] Printing `inf` and `NaN`

Inits

* [x] A type without `init` can't be constructed (`struct S { X: I32; }` then `S(1)`)
* [ ] Dedicated test for init type-argument inference (`Box(1)`)

Programs

* [ ] 3–5 AoC-shaped programs (e.g. parse numbers into a `MutList`, sort with a generic fun; grid simulation with
  classes)

Smaller gaps

* [ ] Escape sequences beyond `\{ \} \" \\ \n`
* [ ] `Never` as a parameter type
* [ ] Const of a generic `T` type ("rejected for now": which diagnostic?)

# Later

* LSP: Rename (useful!)
* LSP: Signature help
* LSP: folding ranges

* Janitor beefup:
  * Maayybe DefiniteReturnCheck should not rely on Janitor and have general `Reachability`
  * Remove unreachable blocks
  * Merge block into its predecessor - when - predecessor has only this block as successor and block
                                              has only that succesor.
  * Remove empty blocks that only jump, copy terminator into predecessor
  * Fold constant `branch, switchenum` and turn into `goto`
  * Merge identical return blocks (i.e. `return Unit`?)

# Ideas

[Ideas](IDEAS.md)

* refactor: Split (Lex)Token and SyntaxToken
    * Id => .Text
    * StringText => Text Token + StringEscape token; SyntaxFacts.IsEscape/GetEsxcapedText is source of truth
    * NumLiteral => Split into Number + Suffix
    * Lexer emits Token (struct, Kind + Range)
    * Parser translates to SyntaxToken (Kind + Range, with Parent, trivia and whatnot)
* refactor: Rework syntax tree; Trivia to Tokens; Concrete SyntaxNode construction
    * SyntaxToken = SyntaxNode; removed SyntaxElement
    * Put trivia on tokens; Range not nullable!!
    * Put GarbageSyntax as trivia on tokens
    * Parser TryXX returns null, if grammar does not start here. Remove FirstSets that way
    * Remove diagnostics from events
    * construct Tree directly; remove events
    * Take slots in tree constructor