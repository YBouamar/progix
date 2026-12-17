namespace Progix.IntegrationTests.Infrastructure;

/// <summary>Base des classes de tests : base partagée, session du directeur et aides de mise en place.</summary>
[Collection(CollectionIntegration.Nom)]
public abstract class TestIntegration(BaseDeTest bd) : IAsyncLifetime
{
    protected BaseDeTest Bd { get; } = bd;
    protected Session Dir { get; private set; } = null!;
    protected Preparation Prep { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        // Sans base, les tests sont ignorés : rien à préparer.
        if (string.IsNullOrWhiteSpace(BaseDeTest.ServeurPostgres)) return;
        Dir = await Bd.ConnecterAsync("directeur");
        Prep = new Preparation(Bd, Dir);
    }

    public Task DisposeAsync() => Task.CompletedTask;
}
