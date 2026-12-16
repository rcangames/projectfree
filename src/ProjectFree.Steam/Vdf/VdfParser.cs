namespace ProjectFree.Steam.Vdf;

/// <summary>An error in Valve KeyValues text. The parser treats input as untrusted data.</summary>
public sealed class VdfParseException(string message, int line) : Exception($"{message} (line {line})")
{
    public int Line { get; } = line;
}

/// <summary>A key with either a string value or an ordered list of child nodes.</summary>
public sealed class VdfNode
{
    public VdfNode(string key, string? value, IReadOnlyList<VdfNode>? children)
    {
        Key = key;
        Value = value;
        Children = children;
    }

    public string Key { get; }

    public string? Value { get; }

    public IReadOnlyList<VdfNode>? Children { get; }

    public bool IsObject => Children is not null;
}

/// <summary>
/// Small, allocation-conscious parser for the KeyValues text format used by Steam files.
/// It supports quoted and unquoted tokens, nested blocks, // comments and escape sequences.
/// It never executes content and enforces size, nesting and token limits.
/// </summary>
public static class VdfParser
{
    public const int MaxInputCharacters = 4 * 1024 * 1024;
    public const int MaxNestingDepth = 32;
    public const int MaxTokens = 500_000;

    public static IReadOnlyList<VdfNode> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > MaxInputCharacters)
        {
            throw new VdfParseException("Input is too large.", 1);
        }

        var parser = new Parser(text);
        return parser.ParseDocument();
    }

    private enum TokenKind
    {
        End,
        String,
        OpenBrace,
        CloseBrace
    }

    private readonly record struct Token(TokenKind Kind, string Value, int Line);

    private sealed class Parser
    {
        private readonly Tokenizer _tokenizer;
        private Token? _lookahead;
        private int _tokenCount;

        public Parser(string text)
        {
            _tokenizer = new Tokenizer(text);
        }

        public IReadOnlyList<VdfNode> ParseDocument()
        {
            var roots = new List<VdfNode>();
            while (Peek().Kind != TokenKind.End)
            {
                var key = ReadExpectedString("Expected a key.");
                roots.Add(ParseValue(key.Value, depth: 0));
            }

            return roots;
        }

        private IReadOnlyList<VdfNode> ParseBlock(int depth)
        {
            var children = new List<VdfNode>();
            while (true)
            {
                var token = Read();
                if (token.Kind == TokenKind.CloseBrace)
                {
                    return children;
                }

                if (token.Kind == TokenKind.End)
                {
                    throw new VdfParseException("Block is not closed.", token.Line);
                }

                if (token.Kind != TokenKind.String)
                {
                    throw new VdfParseException("Expected a key inside the block.", token.Line);
                }

                children.Add(ParseValue(token.Value, depth));
            }
        }

        private VdfNode ParseValue(string key, int depth)
        {
            var next = Read();
            switch (next.Kind)
            {
                case TokenKind.String:
                    return new VdfNode(key, next.Value, null);

                case TokenKind.OpenBrace:
                    if (depth >= MaxNestingDepth)
                    {
                        throw new VdfParseException("Block nesting is too deep.", next.Line);
                    }

                    var children = ParseBlock(depth + 1);
                    return new VdfNode(key, null, children);

                case TokenKind.CloseBrace:
                    throw new VdfParseException("Expected a value before '}'.", next.Line);

                default:
                    throw new VdfParseException("Expected a value.", next.Line);
            }
        }

        private Token Peek()
        {
            _lookahead ??= ReadFromTokenizer();
            return _lookahead.Value;
        }

        private Token Read()
        {
            if (_lookahead is not null)
            {
                var token = _lookahead.Value;
                _lookahead = null;
                return token;
            }

            return ReadFromTokenizer();
        }

        private Token ReadFromTokenizer()
        {
            var token = _tokenizer.Next();
            _tokenCount++;
            if (_tokenCount > MaxTokens)
            {
                throw new VdfParseException("Input contains too many tokens.", token.Line);
            }

            return token;
        }

        private Token ReadExpectedString(string message)
        {
            var token = Read();
            if (token.Kind != TokenKind.String)
            {
                throw new VdfParseException(message, token.Line);
            }

            return token;
        }
    }

    private sealed class Tokenizer(string text)
    {
        private readonly string _text = text;
        private int _index;
        private int _line = 1;

        public Token Next()
        {
            SkipTrivia();
            if (_index >= _text.Length)
            {
                return new Token(TokenKind.End, string.Empty, _line);
            }

            var current = _text[_index];
            switch (current)
            {
                case '{':
                    _index++;
                    return new Token(TokenKind.OpenBrace, "{", _line);
                case '}':
                    _index++;
                    return new Token(TokenKind.CloseBrace, "}", _line);
                case '"':
                    return ReadQuoted();
                default:
                    return ReadUnquoted();
            }
        }

        private void SkipTrivia()
        {
            while (_index < _text.Length)
            {
                var current = _text[_index];
                if (char.IsWhiteSpace(current))
                {
                    if (current == '\n')
                    {
                        _line++;
                    }

                    _index++;
                    continue;
                }

                if (current == '/' && _index + 1 < _text.Length && _text[_index + 1] == '/')
                {
                    _index += 2;
                    while (_index < _text.Length && _text[_index] != '\n')
                    {
                        _index++;
                    }

                    continue;
                }

                break;
            }
        }

        private Token ReadQuoted()
        {
            var line = _line;
            _index++; // opening quote
            var builder = new System.Text.StringBuilder();

            while (_index < _text.Length)
            {
                var current = _text[_index++];
                if (current == '"')
                {
                    return new Token(TokenKind.String, builder.ToString(), line);
                }

                if (current is '\n' or '\r' or '\0')
                {
                    throw new VdfParseException("Quoted string contains a line break or null character.", line);
                }

                if (current == '\\')
                {
                    if (_index >= _text.Length)
                    {
                        break;
                    }

                    var escaped = _text[_index++];
                    builder.Append(escaped switch
                    {
                        'n' => '\n',
                        't' => '\t',
                        'r' => '\r',
                        _ => escaped
                    });
                    continue;
                }

                builder.Append(current);
            }

            throw new VdfParseException("Quoted string is not closed.", line);
        }

        private Token ReadUnquoted()
        {
            var line = _line;
            var start = _index;
            while (_index < _text.Length)
            {
                var current = _text[_index];
                if (char.IsWhiteSpace(current) || current is '{' or '}' or '"' or '\0')
                {
                    break;
                }

                _index++;
            }

            if (_index == start)
            {
                throw new VdfParseException("Unexpected character in input.", line);
            }

            return new Token(TokenKind.String, _text[start.._index], line);
        }
    }
}
