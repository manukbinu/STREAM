namespace CompanyERP.Common.Application.Messaging;

/// <summary>A request handled by exactly one <see cref="IHandler{TRequest, TResponse}"/>.</summary>
public interface IRequest<TResponse>;

/// <summary>A request that changes state. Commands run inside a unit of work (added with the database foundation).</summary>
public interface ICommand<TResponse> : IRequest<TResponse>;

/// <summary>A read-only request.</summary>
public interface IQuery<TResponse> : IRequest<TResponse>;
