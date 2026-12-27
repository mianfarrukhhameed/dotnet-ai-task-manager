using Fistix.TaskManager.ViewModel.Commands.Knowledge;
using Fistix.TaskManager.ViewModel.Validators.Knowledge;
using FluentValidation.TestHelper;

namespace Fistix.TaskManager.AiLayer.Tests;

public class KnowledgeCommandValidatorTests
{
    [Fact]
    public void Query_RejectsEmptyQuestion()
    {
        var result = new KnowledgeQueryCommandValidator().TestValidate(new KnowledgeQueryCommand { Question = "" });
        result.ShouldHaveValidationErrorFor(x => x.Question);
    }

    [Fact]
    public void Query_AcceptsValidQuestion()
    {
        var result = new KnowledgeQueryCommandValidator().TestValidate(new KnowledgeQueryCommand { Question = "What is the on-call policy?" });
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Upload_RejectsEmptyContent()
    {
        var result = new UploadKnowledgeDocumentCommandValidator().TestValidate(new UploadKnowledgeDocumentCommand
        {
            FileName = "notes.md",
            Content = ""
        });
        result.ShouldHaveValidationErrorFor(x => x.Content);
    }

    [Fact]
    public void Delete_RejectsEmptyId()
    {
        var result = new DeleteKnowledgeDocumentCommandValidator().TestValidate(new DeleteKnowledgeDocumentCommand());
        result.ShouldHaveValidationErrorFor(x => x.DocumentExternalId);
    }
}
