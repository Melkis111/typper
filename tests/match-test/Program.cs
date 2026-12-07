using System;
using System.Collections.Generic;
using Typper;

internal static class MatchTest
{
    private static int _failed;

    private static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (!ok) _failed++;
    }

    private static List<string> Words(string text)
    {
        return Continuation.SplitWords(text);
    }

    private static int Main()
    {
        Check("split empty", Continuation.SplitWords("   ").Count == 0);
        Check("split whitespace", string.Join("|", Words("one  two\nthree\tfour")) == "one|two|three|four");

        List<string> caret = Words("|word next│ │ |");
        Check("split caret artifacts", caret.Count == 2 && caret[0] == "word" && caret[1] == "next");

        Check("join batch", Continuation.JoinBatch(new List<string> { "a", "b", "c" }, 1, 2) == "b c ");

        Check("match punctuation", Continuation.ResumeIndex(new List<string> { "Hello," }, new List<string> { "hello", "next" }) == 1);
        Check("match l/1", Continuation.ResumeIndex(new List<string> { "l1ne" }, new List<string> { "llne", "x" }) == 1);
        Check("match o/0", Continuation.ResumeIndex(new List<string> { "c0de" }, new List<string> { "code", "x" }) == 1);
        Check("match cyrillic", Continuation.ResumeIndex(new List<string> { "Привет" }, new List<string> { "привет,", "мир" }) == 1);

        List<string> full = Words("alpha bravo charlie delta echo foxtrot golf hotel india juliet kilo lima");
        List<string> typed = full.GetRange(0, 6);
        Check("resume static text", Continuation.ResumeIndex(typed, full) == 6);
        Check("resume finished", Continuation.ResumeIndex(full, full) == full.Count);

        List<string> next = Words("mike november oscar papa quebec romeo sierra tango");
        Check("resume new window", Continuation.ResumeIndex(typed, next) == 0);

        List<string> repeated = Words("one two three x one two three four");
        Check("resume rightmost", Continuation.ResumeIndex(Words("one two three"), repeated) == 7);

        List<string> scrolledWindow = Words("three four five six seven eight nine ten");
        Check("resume longest context", Continuation.ResumeIndex(Words("one two three four five six seven eight"), scrolledWindow) == 6);

        Check("overlap none", Continuation.Overlap(Words("a b c"), Words("x y z")) == 0);
        Check("overlap some", Continuation.Overlap(Words("a b c"), Words("c d b")) == 2);

        Check("empty capture safe", Continuation.ResumeIndex(typed, new List<string>()) == 0);

        Console.WriteLine(_failed == 0 ? "RESULT: PASS" : "RESULT: FAIL " + _failed);
        return _failed == 0 ? 0 : 1;
    }
}
