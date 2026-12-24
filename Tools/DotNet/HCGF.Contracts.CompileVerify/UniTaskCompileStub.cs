using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

namespace Cysharp.Threading.Tasks
{
    /// <summary>
    /// Minimal compile-only UniTask harness for pure .NET Standard 2.1 / L1-L4 offline verification.
    /// Never included in Unity builds (real com.cysharp.unitask is used inside Unity).
    /// </summary>
    [AsyncMethodBuilder(typeof(UniTaskMethodBuilder))]
    public readonly struct UniTask
    {
        private readonly Task _task;
        public static UniTask CompletedTask => new UniTask(Task.CompletedTask);

        public UniTask(Task task) => _task = task;
        public Task AsTask() => _task ?? Task.CompletedTask;
        public TaskAwaiter GetAwaiter() => AsTask().GetAwaiter();
        public void Forget() { }

        public static UniTask<T> FromResult<T>(T value) => new UniTask<T>(Task.FromResult(value));
        public static UniTask Yield() => CompletedTask;
        public static UniTask Delay(int millisecondsDelay) => new UniTask(Task.Delay(millisecondsDelay));
        public static UniTask Delay(TimeSpan delay, System.Threading.CancellationToken cancellationToken = default)
            => new UniTask(Task.Delay(delay, cancellationToken));

        public static UniTask WhenAll(System.Collections.Generic.IEnumerable<UniTask> tasks)
        {
            if (tasks == null) return CompletedTask;
            var list = new System.Collections.Generic.List<Task>();
            foreach (var t in tasks) list.Add(t.AsTask());
            return new UniTask(Task.WhenAll(list));
        }

        public static UniTask WhenAll(params UniTask[] tasks)
            => WhenAll((System.Collections.Generic.IEnumerable<UniTask>)tasks);
    }

    [AsyncMethodBuilder(typeof(UniTaskMethodBuilder<>))]
    public readonly struct UniTask<T>
    {
        private readonly Task<T> _task;
        public UniTask(T result) => _task = Task.FromResult(result);
        public UniTask(Task<T> task) => _task = task;
        public Task<T> AsTask() => _task ?? Task.FromResult<T>(default);
        public TaskAwaiter<T> GetAwaiter() => AsTask().GetAwaiter();
    }

    public struct UniTaskMethodBuilder
    {
        private AsyncTaskMethodBuilder _inner;
        public static UniTaskMethodBuilder Create() => new UniTaskMethodBuilder { _inner = AsyncTaskMethodBuilder.Create() };
        public void Start<TStateMachine>(ref TStateMachine stateMachine) where TStateMachine : IAsyncStateMachine => _inner.Start(ref stateMachine);
        public void SetStateMachine(IAsyncStateMachine stateMachine) => _inner.SetStateMachine(stateMachine);
        public void SetException(Exception exception) => _inner.SetException(exception);
        public void SetResult() => _inner.SetResult();
        public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : INotifyCompletion where TStateMachine : IAsyncStateMachine => _inner.AwaitOnCompleted(ref awaiter, ref stateMachine);
        public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : ICriticalNotifyCompletion where TStateMachine : IAsyncStateMachine => _inner.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
        public UniTask Task => new UniTask(_inner.Task);
    }

    public struct UniTaskMethodBuilder<T>
    {
        private AsyncTaskMethodBuilder<T> _inner;
        public static UniTaskMethodBuilder<T> Create() => new UniTaskMethodBuilder<T> { _inner = AsyncTaskMethodBuilder<T>.Create() };
        public void Start<TStateMachine>(ref TStateMachine stateMachine) where TStateMachine : IAsyncStateMachine => _inner.Start(ref stateMachine);
        public void SetStateMachine(IAsyncStateMachine stateMachine) => _inner.SetStateMachine(stateMachine);
        public void SetException(Exception exception) => _inner.SetException(exception);
        public void SetResult(T result) => _inner.SetResult(result);
        public void AwaitOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : INotifyCompletion where TStateMachine : IAsyncStateMachine => _inner.AwaitOnCompleted(ref awaiter, ref stateMachine);
        public void AwaitUnsafeOnCompleted<TAwaiter, TStateMachine>(ref TAwaiter awaiter, ref TStateMachine stateMachine)
            where TAwaiter : ICriticalNotifyCompletion where TStateMachine : IAsyncStateMachine => _inner.AwaitUnsafeOnCompleted(ref awaiter, ref stateMachine);
        public UniTask<T> Task => new UniTask<T>(_inner.Task);
    }
}
