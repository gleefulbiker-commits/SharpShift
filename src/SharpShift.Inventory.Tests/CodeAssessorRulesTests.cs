using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using NUnit.Framework;
using SharpShift.Inventory.Assessment;

namespace SharpShift.Assessment.Tests;

[TestFixture]
public class CodeAssessorRulesTests
{
    private string _file = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _file = Path.GetTempFileName();
    }

    [TearDown]
    public void TearDown()
    {
        File.Delete(_file);
    }

    [TestCase("true", 1)]
    [TestCase(" false ", 0)]
    public async Task AssessForWebHttpRequestAsync_ReturnsModelResult(string response, int expectedCount)
    {
        const string source = "var client = new HttpWebRequest();";
        await File.WriteAllTextAsync(_file, source);
        var chat = new TestChatService(response);
        var kernel = CreateKernel(chat);

        var findings = await CodeAssessorRules.AssessForHttpWebRequestAsync(_file, kernel);

        Assert.That(findings, Has.Count.EqualTo(expectedCount));
        if (expectedCount == 1)
        {
            Assert.That(findings[0].FilePath, Is.EqualTo(_file));
            Assert.That(findings[0].RuleId, Is.EqualTo("AR001"));
            Assert.That(findings[0].Category, Is.EqualTo("HttpWebRequest"));
        }
        Assert.That(chat.History, Is.Not.Null);
        Assert.That(chat.History![0].Role, Is.EqualTo(AuthorRole.System));
        Assert.That(chat.History[0].Content, Does.Contain("HttpWebRequest"));
        Assert.That(chat.History[1].Role, Is.EqualTo(AuthorRole.User));
        Assert.That(chat.History[1].Content, Is.EqualTo(source));
    }

    [TestCase("")]
    [TestCase("maybe")]
    [TestCase("true, because the code uses HttpWebRequest")]
    public void AssessForWebHttpRequestAsync_InvalidResponse_Throws(string response)
    {
        var kernel = CreateKernel(new TestChatService(response));

        Assert.That(async () => await CodeAssessorRules.AssessForHttpWebRequestAsync(_file, kernel),
            Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void AssessForWebHttpRequestAsync_MissingChatService_Throws()
    {
        Assert.That(async () => await CodeAssessorRules.AssessForHttpWebRequestAsync(_file, new Kernel()),
            Throws.Exception);
    }

    [Test]
    public void AssessForWebHttpRequestAsync_Cancelled_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var kernel = CreateKernel(new TestChatService("true"));

        Assert.That(async () => await CodeAssessorRules.AssessForHttpWebRequestAsync(_file, kernel, cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private static Kernel CreateKernel(TestChatService chat)
    {
        var builder = Kernel.CreateBuilder();
        builder.Services.AddSingleton<IChatCompletionService>(chat);
        return builder.Build();
    }
}
