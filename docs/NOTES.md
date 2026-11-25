 # Axl Project
                                       ≽(◕ ᴗ ◕)≼                                      

# Now

* Miri: Use const string values directly
* Miri: ?? `_Vm.BufferFreeze` as a guard

* Accessibility: `_Name` = Visible to compilation. `IsInternal = name "_" || Owner.IsInternal`
  * Taxl: `@internals-visible`
  
* Remove overloads!!! Keep only `-` by arity

* => Target typed number literals

* Miri optimizations:
  * 2 args to intrinsic rather than array

```
//@run
if (K.A) PrintLine("yes");
struct K { pub const A: Bool = true; }
```

``` 
//@run
let list = MutList[I32].Empty();
list.Add(1); 
PrintLine(list.At(0));
```

# Questions / Little ones

* How to test BaseLib. Test `MutList`, `String`

* ?? MiriValue as union: MiriStackValue, MiriHeapValue
* ?? `interanl` accessibility via `_Name` and private via something else?

* ?? Remove or rework fun overloads. Where they are used:
  * *arity*: Negate, Subtract
  * *type*:  `Vec2 * Vec2`, `Vec2 * F64`
  * *type*:  Subscripts `a[1]`, `a[1..2]`
  * *type*:  `MutString.Add(String)`, `.Add(Char)`, other string apis `IndexOf, Contains, Split`
  * *type*:  Conversion `type.From(U8)`, `.From(I32)* 
  * *type*:  Print/PrintLine, Assert, Panic, Unreachable
  * Idea: Allow only for operators and subscript: After arity if multiple are left, require exact fit (no coercions)
 
* ?? BindLookupResult: Report WrongKind error before anything else; remove isThisField in BindFieldAccess

* Mir: Validator
  * Phase.Monomorphized: Check that everything is concrete. No TypeParams
  * Call with mut return: ref is directly used and never again

* ?? Fun: TokenSet iteration with `i & -i` trick

* Separate IfStmt and IfExpr in syntax (-> SemanticModel.BoundNodeFor tests)

* `const A: Unit = { let a = 1; }` crash

# Milestones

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

# Ideas
[Ideas](IDEAS.md)

* LSP: Signature Help, Folding Ranges, Taxl Annotation completion, Rename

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