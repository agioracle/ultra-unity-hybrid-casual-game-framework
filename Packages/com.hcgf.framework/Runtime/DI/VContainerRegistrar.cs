#if UNITY_5_3_OR_NEWER
using System;
using HCGF.Contracts.Modules;
using VContainer;

namespace HCGF.Runtime.DI
{
    /// <summary>
    /// Bridges DI-agnostic IServiceRegistrar to VContainer.IContainerBuilder inside HCGF.Runtime.
    /// </summary>
    public sealed class VContainerRegistrar : IServiceRegistrar
    {
        private readonly IContainerBuilder _builder;

        public VContainerRegistrar(IContainerBuilder builder)
        {
            _builder = builder ?? throw new ArgumentNullException(nameof(builder));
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
            _builder.Register(resolver => factory(new VContainerResolverAdapter(resolver)),
                singleton ? Lifetime.Singleton : Lifetime.Transient);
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
