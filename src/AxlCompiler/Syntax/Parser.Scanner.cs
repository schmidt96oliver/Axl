using System.Collections.Immutable;
using System.Diagnostics;
using AxlCompiler.Diagnostics;
using AxlCompiler.Text;

namespace AxlCompiler.Syntax;

public partial class Parser
{
    public sealed class ParserStuckException(string message)
        : Exception(message);
    
    /// <summary>
    /// Custom enumerator that asserts the parser has eaten at least one
    /// token inside the loop. Otherwise, throws <see cref="ParserStuckException"/>.
    /// It stops at Eof.
    /// </summary>
    private ref struct LoopGuard(Scanner scanner)
    {
        private int _lastToken = -1;

        public readonly int Current => _lastToken;
            
        [DebuggerHidden]
        [StackTraceHidden]
        public bool MoveNext()
        {
            if (scanner.IsAtEnd)
                return false;
            
            // Can stop means that the continuation probe is finished,
            // but only stop if the scanner has made any progress. Otherwise,
            // empty nodes might be closed.
            if (scanner.CanStop && scanner.Position > _lastToken && _lastToken >= 0)
                return false;
                
            Debug.Assert(scanner.Position >= _lastToken, "Scanner moved backwards. Weird!");
            if (scanner.Position == _lastToken)
                throw new ParserStuckException("Parser did not eat a token and is stuck.");

            _lastToken = scanner.Position;
            return true;
        }

        public readonly LoopGuard GetEnumerator() => this;
    }

    
    /// <summary>
    /// Range of scanner positions claimed by one <see cref="ParseEvent.Report"/>.
    /// </summary>
    private readonly record struct ClaimedRange(int First, int Last);
    
    private closed record ParseEvent
    {
        public sealed record Open : ParseEvent;

        public sealed record Close(SyntaxKind Kind) : ParseEvent;

        public sealed record Eat : ParseEvent;

        /// <summary>
        /// Eats one token and patches it into <paramref name="Kind"/>.
        /// </summary>
        public sealed record EatAs(TokenKind Kind) : ParseEvent;

        /// <summary>
        /// Makes a missing token of <paramref name="Kind"/>.
        /// </summary>
        public sealed record Make(TokenKind Kind) : ParseEvent;

        /// <summary>
        /// Reports an <paramref name="Error"/>. Might be suppressed, if another <see cref="ParseEvent.Report"/> already
        /// claimed that range through its own <paramref name="ClaimedRange"/>.
        /// </summary>
        /// <param name="ClaimedRange">
        /// Range, this diagnostics explains.
        /// Succeeding diagnostics within this range that are suppressible
        /// will be suppressed.
        /// </param>
        /// <param name="IsSuppressible"><c>False</c> will always report this diagnostic.</param>
        public sealed record Report(Diagnostic.Error Error, ClaimedRange ClaimedRange, bool IsSuppressible) : ParseEvent;
    }
    

    private readonly record struct MarkOpen(int OpenEventIndex);

    private readonly record struct MarkClose(int OpenEventIndex);

    
    private sealed class Scanner
    {
        /// <summary>
        /// Amount of <see cref="Peek"/>s allowed between two <see cref="Eat"/>s.
        /// Generous - real lookahead never goes beyond a handful.
        /// </summary>
        private const int MaxFuel = 256;

        /// <summary>
        /// Backstop for everything <see cref="MustEatEachIteration"/> cannot see:
        /// handwritten loops and recursion that re-enters without consuming a token.
        /// Refilled by <see cref="Eat"/>, burned by <see cref="Peek"/>.
        /// </summary>
        private int _fuel;
        
        /// <summary>
        /// Only non-trivia tokens. Must not be modified, but is kept as a list
        /// to avoid another allocation.
        /// </summary>
        private readonly List<Token> _tokens;
        private readonly List<ParseEvent> _events;
        internal readonly SourceText _sourceText;
        private bool _continuationProbeSeen = false;
        private bool _continuationProbeFrozen = false;

        
        /// <summary>
        /// Position is always a gap between tokens. Position <c>i</c> means, the
        /// scanner is sitting before non-trivia token <c>i</c>.
        /// </summary>
        public int Position { get; private set; }

        public Token? Last => Position > 0 ? _tokens[Position - 1] : null;

        public bool IsAtEnd => IsAt(TokenKind.Eof, isGrammarCheck: false);

        /// <summary>
        /// Whether the parser can stop parsing. This happens, when the scanner
        /// is at the end or the continuation probes has been seen and frozen.
        /// </summary>
        public bool CanStop =>  IsAtEnd || _continuationProbeSeen && _continuationProbeFrozen;

        public TokenSet ContinuationsAtProbe { get; private set; } = TokenSet.Empty;


        public Scanner(SourceText sourceText, ImmutableArray<Token> tokens)
        {
            _sourceText = sourceText;

            // This list will be oversized by exactly the amount of trivia tokens.
            // If that every shows up, we could count non-trivia tokens before.
            // But I don't think this will ever show up.
            _tokens = new List<Token>(capacity: tokens.Length);
            foreach (var token in tokens)
            {
                if (!SyntaxFacts.IsTrivia(token.Kind))
                    _tokens.Add(token);
            }

            _events = [];
            Position = 0;
            _fuel = MaxFuel;
        }


        public IEnumerable<ParseEvent> GetEvents()
            => _events;

        /// <summary>
        /// Returns a custom enumerator that asserts the parser has eaten at least one
        /// token inside the loop. Otherwise, throws <see cref="ParserStuckException"/>.
        /// Stops at Eof.
        /// </summary>
        /// <example>
        /// <code>
        /// foreach (var _ in scanner.MustEatEachIteration())
        /// {
        ///     ...
        /// }
        /// </code>
        /// </example>
        public LoopGuard MustEatEachIteration()
            => new(this);
        
        
        public MarkOpen Open()
        {
            _events.Add(new ParseEvent.Open());
            return new MarkOpen(_events.Count - 1);
        }

        public MarkClose Close(MarkOpen openMark, SyntaxKind kind)
        {
            // Take parameter openMark basically only for correctness assertions.
            // It's helpful also to enforce, that the parser knows which
            // node it's closing.
            
            Debug.Assert(_events[openMark.OpenEventIndex] is ParseEvent.Open, 
                $"{nameof(openMark.OpenEventIndex)} was not an open event.");
            Debug.Assert(_events.FindIndex(
                             startIndex: openMark.OpenEventIndex + 1,
                             ev => ev is ParseEvent.Eat or ParseEvent.EatAs or ParseEvent.Make)
                         >= 0,
                "Closed a node which has no tokens.");
            
            _events.Add(new ParseEvent.Close(kind));
            return new MarkClose(openMark.OpenEventIndex);
        }

        public MarkOpen OpenBefore(MarkClose before)
        {
            Debug.Assert(_events[before.OpenEventIndex] is ParseEvent.Open);
            _events.Insert(before.OpenEventIndex, new ParseEvent.Open());
            return new MarkOpen(before.OpenEventIndex);
        }

        public Token Eat()
        {
            Debug.Assert(Position < _tokens.Count);

            if (Peek().Kind is TokenKind.ContinuationProbe)
                _continuationProbeFrozen = true;
            
            _events.Add(new ParseEvent.Eat());
            _fuel = MaxFuel;
            return _tokens[Position++];
        }

        public Token EatContextual(TokenKind? knownKind = null)
        {
            Debug.Assert(Position < _tokens.Count);

            var token = Peek();
            Debug.Assert(knownKind is null || token.ContextualKind == knownKind);
            
            if (token.Kind is TokenKind.ContinuationProbe)
                _continuationProbeFrozen = true;

            _events.Add(new ParseEvent.EatAs(token.ContextualKind));
            _fuel = MaxFuel;
            return _tokens[Position++];
        }
        
        /// <summary>
        /// Same as <see cref="Eat"/>, but asserts, that <paramref name="knownKind"/>
        /// was eaten.
        /// </summary>
        public void EatKnown(TokenKind knownKind)
        {
            var token = Eat();
            Debug.Assert(token.Kind == knownKind);
        }

        public void EatIfPresent(TokenKind kind)
        {
            if (IsAt(kind))
                Eat();
        }
        
        
        /// <summary>
        /// Creates a missing token of <paramref name="kind"/> and reports a
        /// <see cref="Diagnostic.MissingToken"/> on the next token.
        /// </summary>
        /// <param name="expectedSyntax"><c>null</c>: <paramref name="kind"/> will be used.</param>
        public void MakeAndReport(TokenKind kind, ExpectedSyntax? expectedSyntax = null)
        {
            ReportMissingTokenHere(expectedSyntax ?? kind);
            _events.Add(new ParseEvent.Make(kind));
        }
        
        
        public MarkClose EatInto(SyntaxKind nodeKind)
        {
            var node = Open();
            Eat();
            return Close(node, nodeKind);
        }

        /// <summary>
        /// Eats the next token into a <see cref="SyntaxKind.Garbage"/> node and reports
        /// a <see cref="Diagnostic.UnexpectedToken"/>.
        /// </summary>
        public MarkClose EatIntoGarbageAndReport(ExpectedSyntax expectedSyntax)
        {
            var first = Position;
            var node = EatInto(SyntaxKind.Garbage);
            ReportUnexpectedTokensUntilHere(first, expectedSyntax);
            return node;
        }

        
        private void Report(Diagnostic.Error error, ClaimedRange range, bool isSuppressible = false)
            => _events.Add(new ParseEvent.Report(error, range, isSuppressible));

        public void ReportHere(Diagnostic.Error error, bool isSuppressible = false)
            => Report(error, new ClaimedRange(Position, Position), isSuppressible);
        
        public void ReportMissingTokenHere(ExpectedSyntax expectedSyntax)
        {
            if (_continuationProbeSeen) _continuationProbeFrozen = true;
            
            var error = new Diagnostic.MissingToken(
                _sourceText,
                Previous: Last,
                Next: Peek(),
                expectedSyntax);
            ReportHere(error, isSuppressible: true);
        }

        /// <param name="first">
        /// Scanner position in front of the first token that
        /// was unexpected.
        /// </param>
        public void ReportUnexpectedTokensUntilHere(int first, ExpectedSyntax expectedSyntax)
        {
            Debug.Assert(first >= 0);
            Debug.Assert(first < Position, "Empty unexpected token error.");

            // @@ @@ ;
            // ^^       Error
            //   ^  ^   Claimed positions
            // Claim the positions between unexpected tokens
            // and the one thereafter. The unexpected token error
            // will explain any missing token error that appears
            // directly after, but it does not explain missing errors
            // that appear directly before.
            
            var errorToken = _tokens[first];
            var error = new Diagnostic.UnexpectedToken(_sourceText, errorToken, expectedSyntax);
            Report(error,
                new ClaimedRange(first + 1, Position),
                isSuppressible: true);
        }

        
        /// <param name="skipCount"><c>0</c> returns the next token. <c>1</c> the one thereafter and so on.</param>
        public Token Peek(int skipCount = 0)
        {
            if (--_fuel < 0)
                throw new ParserStuckException("Parser peeked too often without advancing and is stuck.");
            
            Debug.Assert(skipCount >= 0);

            if (Position + skipCount < _tokens.Count)
                return _tokens[Position + skipCount];

            Debug.Assert(_tokens[^1].Kind is TokenKind.Eof);
            return _tokens[^1];
        }
        
        /// <summary>
        /// Enumerates all tokens that come up next.
        /// </summary>
        public IEnumerable<Token> PeekAll()
        {
            if (--_fuel < 0)
                throw new ParserStuckException("Parser peeked too often without advancing and is stuck.");
            return _tokens.Skip(Position);
        }


        /// <summary>
        /// Checks whether the scanner is at one of the tokens inside <paramref name="set"/>
        /// after skipping the given amount of tokens. If <paramref name="isGrammarCheck"/> is
        /// <c>true</c>, the <paramref name="set"/> will be added to the <see cref="ContinuationsAtProbe"/>
        /// if scanner is at the probe.
        /// </summary>
        public bool IsAt(TokenSet set, int skip = 0, bool isGrammarCheck = true)
        {
            var token = Peek(skip);
            if (token.Kind is TokenKind.ContinuationProbe)
            {
                _continuationProbeSeen = true;
                if (isGrammarCheck && !_continuationProbeFrozen)
                    ContinuationsAtProbe |= set;

                // The continuation probe must never pass a check, so it
                // collects every continuation.
                return false;
            }

            return set.Contains(token.Kind);
        }
        
        /// <summary>
        /// Checks whether the scanner is at a token of the given <paramref name="kind"/>
        /// after skipping the given amount of tokens. If <paramref name="isGrammarCheck"/> is
        /// <c>true</c>, the <paramref name="kind"/> will be added to the <see cref="ContinuationsAtProbe"/>
        /// if scanner is at the probe.
        /// </summary>
        public bool IsAt(TokenKind kind, int skip = 0, bool isGrammarCheck = true)
        {
            if (kind is TokenKind.ContinuationProbe && Peek().Kind is TokenKind.ContinuationProbe)
                return true;
            return IsAt(TokenSet.Of(kind), skip, isGrammarCheck);
        }

        public bool IsAtContextual(TokenKind kind, int skip = 0, bool isGrammarCheck = true)
        {
            var token = Peek(skip);
            if (token.Kind is TokenKind.ContinuationProbe)
            {
                _continuationProbeSeen = true;
                if (isGrammarCheck && !_continuationProbeFrozen)
                    ContinuationsAtProbe |= kind;

                // The continuation probe must never pass a check, so it
                // collects every continuation.
                return false;
            }

            return token.ContextualKind == kind;
        }

        public bool IsAt(Anchor anchor, bool isGrammarCheck, int skip = 0) 
            => IsAt(anchor.Set, skip, isGrammarCheck);
    }
}