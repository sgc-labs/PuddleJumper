// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

public sealed partial class PjVocabularyTests
{
    [Fact]
    public void SnowflakeIsNamedOnlyInAllowedSentences()
    {
        // allowed: About (its small print: whose Snowflake is; the changelog's lines behind What's new), and what is said of the program itself
        foreach ((string file, string value) in XamlTexts())
        {
            if (file is "AboutWindow.xaml" || OfTheProgram.Contains(value)) { continue; }
            Assert.False(value.Contains("Snowflake", StringComparison.OrdinalIgnoreCase), $"{file}: \"{value}\"");
        }
        string[] allowed = [AboutWindow.SnowflakeText, .. OfTheProgram];
        foreach (string sentence in Sentences())
        {
            // the speed limit's own name, as Windows shows it, is a name to look for, not the word in a sentence
            string words = sentence.Replace(SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName), string.Empty, StringComparison.Ordinal);
            if (words.Contains("Snowflake", StringComparison.OrdinalIgnoreCase)) { Assert.Contains(sentence, allowed); }
        }
        Assert.Contains("Snowflake", AboutWindow.SnowflakeText, StringComparison.Ordinal);
    }

    [Fact]
    public void AboutSaysWhatTheAppIs()
    {
        Assert.Equal("Lets people whose internet is censored connect through this PC.", AboutWindow.Sentence);
        Assert.Equal("Puddle Jumper uses Snowflake, from the Tor Project, but is not made or endorsed by the Tor Project.", AboutWindow.SnowflakeText);
    }

    private static IEnumerable<string> AboutSentences()
    {
        yield return AboutWindow.SnowflakeText;
        yield return AboutWindow.Sentence;
        yield return AboutWindow.DidNotOpenText;
        foreach (SafetyAnswers.Answer answer in SafetyAnswers.All.Concat(SafetyAnswers.ForStandardAccount)) { yield return answer.Text; }
    }
}
