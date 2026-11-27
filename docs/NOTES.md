 # Axl Project
                                       ≽(◕ ᴗ ◕)≼                                      

# Now

//@check
pub mut fun +(a: I32): I32 = a;
  // Too many errors

//@check
let s = S();
let t = s + s;
struct S { pub fun +[T](o: S): S = o; }
  // Don't cry twice

//@check
var s = S();
let t = s + s;
struct S { pub fun +(mut o: S): S = o; }
  // Reject mut arguments and mut return value

# Questions / Little ones

* How to test BaseLib. Test `MutList`, `String`

* Mir: Validator
  * Phase.Monomorphized: Check that everything is concrete. No TypeParams
  * Call with mut return: ref is directly used and never again

* Separate IfStmt and IfExpr in syntax (-> SemanticModel.BoundNodeFor tests)

* LSP weird cycle crash: Exception during binding never resets `_isBinding*` flags and crashes on second access

# Milestones

## Target-typed literals
  * Interaction with generics?

## Accessibility through `_`
  * `_Name` = Visible to compilation. 
  * `IsInternal = name "_" || Owner.IsInternal`
  * Taxl: `@internals-visible`
    `name`	the fun (locals and parameters)
    `_name`	the type
    `_Name`	the compilation
    `Name`	everywhere
  * With lints/naming errors

## Maybe: Struct init 
  * Transition: Named arguments and receiver type argument inference
  * `init` and `_init`. See Claude for details

## Maybe: `@Make(init)`
  * See Claude for details.

## Getters: `get Length: I32 = ...`

# Loose Ends
* Mut exclusivity check

* SemanticModel and Scopes:
  * Record (Scope, LookupOptions) from Binder and removed Completion Probe

# Later

* `===` and `=!=` for reference equality

* Miri flat execution + stack trace + @StackTraceHidden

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

* LSP: Signature help, rename, different semantic tokens for struct and class, folding ranges

* Default arguments
  * Declaration error for `fun A()` and `fun A(a: I32 = 1)`, because they could match the same arity

* Blocks that yield values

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