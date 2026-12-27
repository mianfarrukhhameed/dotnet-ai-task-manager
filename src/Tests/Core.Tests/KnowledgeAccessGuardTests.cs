using Fistix.TaskManager.Core.Abstractions.Services;
using Fistix.TaskManager.Core.DomainModel.Aggregates;
using Fistix.TaskManager.Core.Exceptions;
using Fistix.TaskManager.Core.SecurityModel;

namespace Fistix.TaskManager.Core.Tests;

public class KnowledgeAccessGuardTests
{
    [Fact]
    public void EnsureOwner_AllowsDocumentOwner()
    {
        var owner = CreateUser();
        var document = new KnowledgeDocument { CreatedByUserId = owner.UserProfile.ExternalId };

        var exception = Record.Exception(() => KnowledgeAccessGuard.EnsureOwner(document, owner));

        Assert.Null(exception);
    }

    [Fact]
    public void EnsureOwner_ThrowsForbidden_WhenDocumentBelongsToAnotherUser()
    {
        var owner = CreateUser();
        var other = CreateUser();
        var document = new KnowledgeDocument { CreatedByUserId = owner.UserProfile.ExternalId };

        Assert.Throws<ForbiddenAccessException>(() => KnowledgeAccessGuard.EnsureOwner(document, other));
    }

    [Fact]
    public void EnsureOwner_AllowsJobOwner()
    {
        var owner = CreateUser();
        var job = new KnowledgeIngestJob { CreatedByUserId = owner.UserProfile.ExternalId };

        var exception = Record.Exception(() => KnowledgeAccessGuard.EnsureOwner(job, owner));

        Assert.Null(exception);
    }

    [Fact]
    public void EnsureOwner_ThrowsForbidden_WhenJobBelongsToAnotherUser()
    {
        var owner = CreateUser();
        var other = CreateUser();
        var job = new KnowledgeIngestJob { CreatedByUserId = owner.UserProfile.ExternalId };

        Assert.Throws<ForbiddenAccessException>(() => KnowledgeAccessGuard.EnsureOwner(job, other));
    }

    private static StubCurrentUser CreateUser()
    {
        var profile = new UserProfile
        {
            Name = "dev",
            EmailAddress = "dev@test.com"
        };
        profile.GenerateNewExternalId();
        return new StubCurrentUser { UserProfile = profile, Email = profile.EmailAddress };
    }

    private sealed class StubCurrentUser : ICurrentUserService
    {
        public string Email { get; set; } = string.Empty;
        public bool HasAdminProfile { get; set; }
        public UserProfile UserProfile { get; set; } = new();
    }
}
