 # Axl Project
                                       ≽(◕ ᴗ ◕)≼                                      

# Now

```
//@run
const A: I32 = return 1;
PrintLine(A);
```

```
//@run
const Test: String [  = "Hello"true

_Vm.BufferAt(Test._utf8, 0) = 0xFFu8;
```

```
//@run
if (K.A) PrintLine("yes");
struct K { pub const A: Bool = true; }
```

```
//@run
const A: A.B = 1;
```

`const A: Unit = { let a = 1; }`

# Questions / Little ones

* How to test BaseLib. Test `MutList`, `String`

* ?? BindLookupResult: Report WrongKind error before anything else; remove isThisField in BindFieldAccess

* Mir: Validator
  * Phase.Monomorphized: Check that everything is concrete. No TypeParams
  * Call with mut return: ref is directly used and never again

* Separate IfStmt and IfExpr in syntax (-> SemanticModel.BoundNodeFor tests)

# Milestones

## Remove overloads
    * Only based on arity

## Target-typed literals

## Accessibility through `_`
  * `_Name` = Visible to compilation. 
  * `IsInternal = name "_" || Owner.IsInternal`
  * Taxl: `@internals-visible`

# Loose Ends
* Overload resolution specificity
   `fun A[T](t: T){} fun A[T](t: I32){}   A[I32](1);`
* Operators and generics: `pub fun +[T](t: T)` how do they interact?
* Mut exclusivity check
* RecursiveStructLayout: Only check type args/fields that store by value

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