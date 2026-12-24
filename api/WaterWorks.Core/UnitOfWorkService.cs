using BuzlinkRepository;
using WaterWorks.Infrastructure;

namespace WaterWorks.Core;

/// <summary>
/// The unit of work every service saves through, as in HRIS. CommitChangesAsync may be called any number
/// of times and throws when a save fails. An action that commits more than once, or calls another service
/// that commits, wraps the whole of it in InTransactionAsync so all of it is saved or none of it.
/// </summary>
public interface IUnitOfWorkService : ITransactionalUnitOfWork<WaterWorksContext> { }

public class UnitOfWorkService(WaterWorksContext context) : TransactionalUnitOfWork<WaterWorksContext>(context), IUnitOfWorkService;
