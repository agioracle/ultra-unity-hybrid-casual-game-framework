using System;
using System.Buffers;
using System.Collections.Generic;
using HCGF.Contracts.Economy;
using HCGF.Contracts.Modules;
using HCGF.Contracts.Save;
using HCGF.Kernel.Identity;
using HCGF.Kernel.Results;
using HCGF.Kernel.Time;

[assembly: HcgfModuleAssembly]

namespace HCGF.Kit.Mail
{
    public sealed class MailMessage
    {
        public string MailId { get; internal set; }
        public string Title { get; internal set; }
        public string Body { get; internal set; }
        public string AttachmentItemId { get; internal set; }
        public long AttachmentAmount { get; internal set; }
        public long ExpireUtcMs { get; internal set; }
        public bool IsRead { get; internal set; }
        public bool IsClaimed { get; internal set; }
    }

    public sealed class MailSaveModel : ISaveableModel
    {
        public const string Key = "hcgf.kit.mail.inbox";
        public const int MaxInboxMessages = 100;
        private readonly List<MailMessage> _messages = new List<MailMessage>();

        public string SaveKey => Key;
        public int SchemaVersion => 1;
        public SaveBucket Bucket => SaveBucket.HotProgress;
        public IReadOnlyList<MailMessage> Messages => _messages;

        public MailMessage Find(string mailId)
        {
            for (var i = 0; i < _messages.Count; i++)
                if (string.Equals(_messages[i].MailId, mailId, StringComparison.Ordinal))
                    return _messages[i];
            return null;
        }

        public bool Deliver(ISaveBatch batch, MailMessage mail)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            if (Find(mail.MailId) != null) return false;
            batch.MarkDirty(this);
            while (_messages.Count >= MaxInboxMessages)
            {
                var evictIdx = _messages.FindIndex(m => m.IsClaimed);
                _messages.RemoveAt(evictIdx >= 0 ? evictIdx : 0);
            }
            _messages.Add(mail);
            return true;
        }

        public void MarkDirty(ISaveBatch batch)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            batch.MarkDirty(this);
        }

        public int PruneExpired(ISaveBatch batch, long nowUtcMs)
        {
            if (batch.Bucket != SaveBucket.HotProgress) throw new InvalidOperationException("HotProgress required.");
            var anyExpired = false;
            for (var i = 0; i < _messages.Count; i++)
                if (_messages[i].ExpireUtcMs > 0 && nowUtcMs >= _messages[i].ExpireUtcMs) { anyExpired = true; break; }
            if (!anyExpired) return 0;
            batch.MarkDirty(this);
            return _messages.RemoveAll(m => m.ExpireUtcMs > 0 && nowUtcMs >= m.ExpireUtcMs);
        }

        public void ResetToDefault() => _messages.Clear();

        public void Serialize(IBufferWriter<byte> w)
        {
            SaveBinaryIO.WriteInt32(w, _messages.Count);
            for (var i = 0; i < _messages.Count; i++)
            {
                var m = _messages[i];
                SaveBinaryIO.WriteString(w, m.MailId);
                SaveBinaryIO.WriteString(w, m.Title);
                SaveBinaryIO.WriteString(w, m.Body);
                SaveBinaryIO.WriteString(w, m.AttachmentItemId);
                SaveBinaryIO.WriteInt64(w, m.AttachmentAmount);
                SaveBinaryIO.WriteInt64(w, m.ExpireUtcMs);
                SaveBinaryIO.WriteBool(w, m.IsRead);
                SaveBinaryIO.WriteBool(w, m.IsClaimed);
            }
        }

        public void Deserialize(ReadOnlySpan<byte> p, int v)
        {
            ResetToDefault();
            var off = 0;
            if (!SaveBinaryIO.TryReadInt32(p, ref off, out var c)) return;
            for (var i = 0; i < c; i++)
            {
                if (!SaveBinaryIO.TryReadString(p, ref off, out var id)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var title)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var body)) break;
                if (!SaveBinaryIO.TryReadString(p, ref off, out var item)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var amt)) break;
                if (!SaveBinaryIO.TryReadInt64(p, ref off, out var exp)) break;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var read)) break;
                if (!SaveBinaryIO.TryReadBool(p, ref off, out var claimed)) break;
                _messages.Add(new MailMessage
                {
                    MailId = id, Title = title, Body = body,
                    AttachmentItemId = item, AttachmentAmount = amt,
                    ExpireUtcMs = exp, IsRead = read, IsClaimed = claimed
                });
            }
        }
    }

    public sealed class MailService
    {
        private readonly MailSaveModel _model;
        private readonly ISaveService _save;
        private readonly ILocalClaimLedger _claims;
        private readonly IClock _clock;
        private readonly IRewardFulfillmentPort _optionalFulfillment;

        public IReadOnlyList<MailMessage> Inbox => _model.Messages;

        public MailService(MailSaveModel model, ISaveService save, ILocalClaimLedger claims, IClock clock, IRewardFulfillmentPort optionalFulfillment = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _save = save ?? throw new ArgumentNullException(nameof(save));
            _claims = claims ?? throw new ArgumentNullException(nameof(claims));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _optionalFulfillment = optionalFulfillment;
        }

        public OperationResult Deliver(string mailId, string title, string body, string attachmentItemId = null, long attachmentAmount = 0, long expireUtcMs = 0)
        {
            if (string.IsNullOrWhiteSpace(mailId) || attachmentAmount < 0) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                var added = _model.Deliver(batch, new MailMessage
                {
                    MailId = mailId.Trim(),
                    Title = title ?? string.Empty,
                    Body = body ?? string.Empty,
                    AttachmentItemId = attachmentItemId ?? string.Empty,
                    AttachmentAmount = attachmentAmount,
                    ExpireUtcMs = expireUtcMs
                });
                return added ? _save.Commit(batch).ToOperationResult(mailId) : OperationResult.Completed(mailId);
            }
        }

        public OperationResult ClaimAttachment(string mailId, OperationId opId)
        {
            if (string.IsNullOrWhiteSpace(mailId) || !opId.IsValid) return OperationResult.Rejected(ErrorCode.InvalidArgument);
            var msg = _model.Find(mailId);
            if (msg == null) return OperationResult.Rejected(new ErrorCode("mail_not_found"));
            if (msg.ExpireUtcMs > 0 && _clock.UtcNowMilliseconds >= msg.ExpireUtcMs)
                return OperationResult.Rejected(new ErrorCode("mail_expired"));
            if (msg.IsClaimed) return OperationResult.Completed(opId.Value);

            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                if (!_claims.TryReserveOnce(batch, opId)) return OperationResult.Completed(opId.Value);
                _model.MarkDirty(batch);
                msg.IsRead = true;
                msg.IsClaimed = true;
                if (_optionalFulfillment != null && !string.IsNullOrEmpty(msg.AttachmentItemId) && msg.AttachmentAmount > 0)
                {
                    var g = _optionalFulfillment.PrepareGrantLocal(
                        batch, RewardSpec.Local(msg.AttachmentItemId, msg.AttachmentAmount), "mail:" + msg.MailId, opId);
                    if (!g.Succeeded) return g;
                }
                return _save.Commit(batch).ToOperationResult(opId.Value);
            }
        }

        public int PruneExpired()
        {
            using (var batch = _save.BeginBatch(SaveBucket.HotProgress))
            {
                var removed = _model.PruneExpired(batch, _clock.UtcNowMilliseconds);
                if (removed > 0) _save.Commit(batch);
                return removed;
            }
        }
    }

    [HcgfModule(Id = "hcgf.kit.mail", DisplayName = "HCGF Mail Kit", Order = 167, Platforms = HcgfPlatforms.All)]
    [HcgfModuleCategory(ModuleCategory.LiveOps)]
    [HcgfModuleSave(MailSaveModel.Key, 1)]
    [HcgfRequiresCapability(typeof(ISaveService))]
    [HcgfRequiresCapability(typeof(ILocalClaimLedger))]
    [HcgfRequiresCapability(typeof(IClock))]
    [HcgfOptionalCapability(typeof(IRewardFulfillmentPort))]
    [HcgfProvidesCapability(typeof(MailService))]
    internal sealed class MailKitInstaller : IHcgfModuleInstaller
    {
        public void Install(IServiceRegistrar registrar, IModuleInstallContext context)
        {
            registrar.RegisterSingletonAsSelfAnd<MailSaveModel, ISaveableModel>();
            registrar.RegisterFactory<MailService>(r =>
            {
                r.TryResolve<IRewardFulfillmentPort>(out var fulfill);
                return new MailService(r.Resolve<MailSaveModel>(), r.Resolve<ISaveService>(), r.Resolve<ILocalClaimLedger>(), r.Resolve<IClock>(), fulfill);
            });
        }
    }
}
