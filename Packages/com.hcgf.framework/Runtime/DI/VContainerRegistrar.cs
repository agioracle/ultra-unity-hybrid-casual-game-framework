#if UNITY_5_3_OR_NEWER
using System;
using System.Collections.Generic;
using HCGF.Contracts.Lifecycle;
using HCGF.Contracts.Modules;
using VContainer;

namespace HCGF.Runtime.DI
{
    /// <summary>
    /// Bridges DI-agnostic IServiceRegistrar to VContainer.IContainerBuilder inside HCGF.Runtime.
    /// Handles VContainer 1.17 CollectionInstanceProvider multi-factory registrations cleanly
    /// (allowing multiple RegisterFactory&lt;TContract&gt; bindings for IMemoryPressureResponder,
    /// IConfigTableLoader, IBootStep, etc.) while preserving exact singleton &amp; IDisposable lifetime semantics.
    /// </summary>
    public sealed class VContainerRegistrar : IServiceRegistrar
    {
        private readonly IContainerBuilder _builder;
        private readonly FactoryDisposableTracker _disposables = new FactoryDisposableTracker();

        public VContainerRegistrar(IContainerBuilder builder)
        {
            _builder = builder ?? throw new ArgumentNullException(nameof(builder));
            // Register via Lifetime.Singleton factory so VContainer automatically invokes Dispose() on LifetimeScope teardown
            _builder.Register(_ => _disposables, Lifetime.Singleton);
            _builder.RegisterBuildCallback(r =>
            {
                r.Resolve<FactoryDisposableTracker>();
                // Eagerly activate IMemoryPressureService (when registered) so Application.lowMemory is hooked
                // automatically for every game project without requiring manual RegisterBuildCallback boilerplate.
                r.TryResolve<IMemoryPressureService>(out _);
            });
        }

        public void RegisterSingleton<TImpl>() where TImpl : class
            => _builder.Register<TImpl>(Lifetime.Singleton);

        public void RegisterSingleton<TImpl, TContract>() where TImpl : class, TContract
            => _builder.Register<TImpl>(Lifetime.Singleton).As<TContract>();

        public void RegisterSingleton<TImpl, TContract1, TContract2>() where TImpl : class, TContract1, TContract2
            => _builder.Register<TImpl>(Lifetime.Singleton).As<TContract1>().As<TContract2>();

        public void RegisterSingletonAsSelfAnd<TImpl, TContract>() where TImpl : class, TContract
            => _builder.Register<TImpl>(Lifetime.Singleton).AsSelf().As<TContract>();

        public void RegisterSingletonAsSelfAnd<TImpl, TContract1, TContract2>() where TImpl : class, TContract1, TContract2
            => _builder.Register<TImpl>(Lifetime.Singleton).AsSelf().As<TContract1>().As<TContract2>();

        public void RegisterTransient<TImpl, TContract>() where TImpl : class, TContract
            => _builder.Register<TImpl>(Lifetime.Transient).As<TContract>();

        public void RegisterInstance<TInstance>(TInstance instance) where TInstance : class
            => _builder.RegisterInstance(instance);

        public void RegisterFactory<TContract>(Func<IServiceResolver, TContract> factory, bool singleton = true)
        {
            if (factory == null) throw new ArgumentNullException(nameof(factory));
            if (!singleton)
            {
                _builder.Register(resolver => factory(new VContainerResolverAdapter(resolver)), Lifetime.Transient);
                return;
            }

            // VContainer 1.17 CollectionInstanceProvider throws ConflictImplementationType when two
            // Lifetime.Singleton Func registrations share the same TContract ImplementationType.
            // Memoizing the singleton per registration + tracking IDisposable on FactoryDisposableTracker
            // preserves exact singleton & teardown semantics across both single Resolve<T> and IEnumerable<T>.
            var created = false;
            TContract cached = default;
            _builder.Register(resolver =>
            {
                if (!created)
                {
                    cached = factory(new VContainerResolverAdapter(resolver));
                    created = true;
                    if (cached is IDisposable disp)
                        _disposables.Track(disp);
                }
                return cached;
            }, Lifetime.Transient);
        }

#if ENABLE_IL2CPP
        // Generic interface calls alone can leave IL2CPP without a shared implementation
        // for a registrar overload. Root each reference-type signature without executing it.
        [UnityEngine.Scripting.Preserve]
        private static void PreserveRegistrarMethods(VContainerRegistrar registrar, VContainerResolverAdapter resolver)
        {
            registrar.RegisterSingleton<object>();
            registrar.RegisterSingleton<object, object>();
            registrar.RegisterSingleton<object, object, object>();
            registrar.RegisterSingletonAsSelfAnd<object, object>();
            registrar.RegisterSingletonAsSelfAnd<object, object, object>();
            registrar.RegisterTransient<object, object>();
            registrar.RegisterInstance<object>(null);
            registrar.RegisterFactory<object>(_ => null);
            resolver.Resolve<object>();
            resolver.TryResolve<object>(out _);
        }
#endif

        private sealed class FactoryDisposableTracker : IDisposable
        {
            private readonly List<IDisposable> _tracked = new List<IDisposable>();
            private readonly HashSet<IDisposable> _seen = new HashSet<IDisposable>();

            public void Track(IDisposable disposable)
            {
                if (disposable != null && _seen.Add(disposable))
                    _tracked.Add(disposable);
            }

            public void Dispose()
            {
                for (var i = _tracked.Count - 1; i >= 0; i--)
                {
                    try { _tracked[i]?.Dispose(); } catch { }
                }
                _tracked.Clear();
                _seen.Clear();
            }
        }

        private sealed class VContainerResolverAdapter : IServiceResolver
        {
            private readonly IObjectResolver _resolver;
            public VContainerResolverAdapter(IObjectResolver resolver) => _resolver = resolver;
            public T Resolve<T>() => _resolver.Resolve<T>();
            public bool TryResolve<T>(out T service) => _resolver.TryResolve(out service);
        }
    }
}
#endif
