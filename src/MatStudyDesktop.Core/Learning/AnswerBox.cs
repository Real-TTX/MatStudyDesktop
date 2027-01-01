using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Learning;

/// <summary>The answers the server does not have yet, the oldest first. They lie in a small file too and so survive the end of the program.</summary>
public sealed class AnswerBox
{
    /// <summary>So many go in one request.</summary>
    public const int Most = 200;

    /// <param name="MayBeThere">It was sent, and nobody knows whether it has arrived.</param>
    private sealed record Waiting(CardAnswer Answer, bool MayBeThere = false);

    private sealed record Content
    {
        public IReadOnlyList<Waiting> Answers { get; init; } = [];
    }

    private readonly Lock _gate = new();
    private readonly JsonFile<Content> _file;
    private IReadOnlyList<Waiting> _waiting;
    private HashSet<Guid> _sentFirst = [];

    public AnswerBox(string path)
    {
        _file = new JsonFile<Content>(path);
        _waiting = _file.Read().Answers;
    }

    public IReadOnlyList<CardAnswer> Answers { get { lock (_gate) return [.. _waiting.Select(one => one.Answer)]; } }

    public void Add(CardAnswer answer) { lock (_gate) Keep([.. _waiting, new Waiting(answer)]); }

    /// <summary>The next ones for the server. From here on it may have them, until <see cref="Remove"/> or <see cref="NeverLeft"/>.</summary>
    public IReadOnlyList<CardAnswer> Send()
    {
        lock (_gate)
        {
            var next = _waiting.Take(Most).ToList();
            _sentFirst = [.. next.Where(one => !one.MayBeThere).Select(one => one.Answer.Key)];
            if (_sentFirst.Count > 0) Keep([.. next.Select(one => one with { MayBeThere = true }), .. _waiting.Skip(Most)]);
            return [.. next.Select(one => one.Answer)];
        }
    }

    /// <summary>The server has these.</summary>
    public void Remove(IReadOnlyList<CardAnswer> answers) { lock (_gate) Keep([.. _waiting.Where(one => !answers.Contains(one.Answer))]); }

    /// <summary>There was no connection for the last <see cref="Send"/>: what it sent for the first time is only here.</summary>
    public void NeverLeft() { lock (_gate) Keep([.. _waiting.Select(one => _sentFirst.Contains(one.Answer.Key) ? one with { MayBeThere = false } : one)]); }

    /// <summary>Takes an answer back. False: the server has it, or may have it.</summary>
    public bool TakeBack(CardAnswer answer)
    {
        lock (_gate)
        {
            if (!_waiting.Any(one => one.Answer.Key == answer.Key && !one.MayBeThere)) return false;
            Keep([.. _waiting.Where(one => one.Answer.Key != answer.Key)]);
            return true;
        }
    }

    public void Clear() { lock (_gate) Keep([]); }

    private void Keep(IReadOnlyList<Waiting> waiting)
    {
        _waiting = waiting;
        try { _file.Update(_ => new Content { Answers = waiting }); }
        // A full disk or a virus scanner: they wait here, and the next answer writes them all.
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }
}
