# Axl Project

                                       ≽(◕ ᴗ ◕)≼                                      

# Now

**Int with overflow intrinsics**
  * `add.i32.wrapped` and `add.i32.ovf` side-by-side
  * Mir gets two targets. + is lowered to
    ```
    _0, _1 = add.i32.ovf
    panic_if _1 "Integer overflow"
    ```
  * Lower `Panic` to `panic_if true "..."`
  * Lowers `Assert/Require` to `panic_if _cond "Assertion failed: PURE EXPR TEXT"`

* Fix: If BaseLib has errors, tests fail with a mapping error
    * Have _one_ BaseLib test (no errors), have all others skip if so

* Reorganize test corpus with AI

-----
Fib:     564139 instructions,  152627 calls, 0 allocations,    312016 used fuel
For:     900010 instructions,  2 calls,      0 allocations,    600001 used fuel
IntLoop: 2200003 instructions, 600001 calls, 0 allocations,    1400000 used fuel
MutList: 294330 instructions,  89050 calls,  11 allocations,   117114 used fuel
String:  205003 instructions,  50001 calls,  5000 allocations, 85000 used fuel
Structs: 500024 instructions,  140005 calls, 0 allocations,    300004 used fuel

| Method | Program | Mean      | Error    | StdDev   | Gen0       | Gen1     | Allocated |
|------- |-------- |----------:|---------:|---------:|-----------:|---------:|----------:|
| Run    | Fib     |  64.04 ms | 1.264 ms | 2.076 ms | 24222.2222 | 666.6667 | 193.62 MB |
| Run    | ForLoop |  40.31 ms | 0.463 ms | 0.433 ms | 12846.1538 |        - |    103 MB |
| Run    | IntLoop | 226.22 ms | 3.149 ms | 2.630 ms | 86333.3333 | 333.3333 |  689.7 MB |
| Run    | MutList |  32.08 ms | 0.629 ms | 0.646 ms | 11187.5000 |  93.7500 |  89.34 MB |
| Run    | Strings |  27.08 ms | 0.360 ms | 0.301 ms |  9781.2500 |  93.7500 |  78.09 MB |
| Run    | Structs |  65.31 ms | 1.193 ms | 1.116 ms | 21625.0000 |        - | 172.59 MB |

# Questions / Little ones

* How to test BaseLib. Test `MutList`, `String`

* ?? What happens `const S: Struct = ...; S.Field = 1; S.MutMethod();`

* Mir: Validator
    * Phase.Monomorphized: Check that everything is concrete. No TypeParams
    * Call with mut return: ref is directly used and never again

* Separate IfStmt and IfExpr in syntax (-> SemanticModel.BoundNodeFor tests)
  * Rule: Might be settled by ";" discard, no ";" => return. Similar to block return values.

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

* ?? Move infinite instantiation check to monomorphizer

# Milestones

**Integer small ones**
    * `1 div 2` and `1 mod 2`. Euclidean, source-declarable. With unchecked intrinsics
    * `div`, `mod` bind between + and *: `1 + 2*3 mod 4` <=> `1 + ((2*3) mod 4)`
    * Int -> Float conversion; Int widening
    * `1 / 2` on I32/I64 returns F32/F64

**Target-typed literals**
    * Interaction with generics?

# Loose Ends

* Mut exclusivity check

* SemanticModel and Scopes:
    * Record (Scope, LookupOptions) from Binder and removed Completion Probe

# Later

* `===` and `=!=` for reference equality

* Miri flat execution + stack trace + @StackTraceHidden
* `@_Transparent` from Swift: strack traces don't go inside; forced inlining; syntax become that of the caller

* LSP: Signature help, rename, different semantic tokens for struct and class, folding ranges

* Default arguments
    * Declaration error for `fun A()` and `fun A(a: I32 = 1)`, because they could match the same arity
* Blocks that yield values
* Tuples 
* Getters: `get Length: I32 = ...`

* Mir Inliner
    * Measure performance for number heavy code before and after!
    * `@Inline`, `@NoInline` + small size threshold

* Mir Analysis
    * Unreachable code analysis
        * Build HashSet for reachable StmtSyntax by walk on MIR. Then walk over syntax tree to report.
    * Read/Write analysis
        * Unused variables
        * 'var' can be 'let'
        * unecessary parameter 'mut' + self
        * unecessary assignment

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