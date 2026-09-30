namespace AgentConductor.Infrastructure.Persistence;

/// <summary>
/// A DbContext is not thread-safe, but the Dynamic strategy executes independent subtasks in parallel and each
/// of them logs decisions and records steps. All EF repositories in a scope share this gate so that
/// concurrent writers are serialized without the orchestration code knowing about EF.
/// </summary>
public sealed class DbContextGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<IDisposable> EnterAsync(CancellationToken ct)
    {
        await _semaphore.WaitAsync(ct);
        return new Releaser(_semaphore);
    }

    public void Dispose() => _semaphore.Dispose();

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }
}
