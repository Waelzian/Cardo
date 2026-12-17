using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>命令模板库：只保存白名单动作与默认目标，不保存凭据或执行结果。</summary>
public sealed class ServerCommandTemplateService(
    CardoDbContext db,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<ServerCommandTemplateResponse>> ListAsync(
        CancellationToken cancellationToken)
    {
        var rows = await db.ServerCommandTemplates
            .AsNoTracking()
            .OrderBy(x => x.Category)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return rows.Select(ToResponse).ToList();
    }

    public async Task<ServerCommandTemplateResponse> CreateAsync(
        SaveServerCommandTemplateRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var (name, category, action, target, description) = Validate(request);
        var now = clock.UtcNow;

        var entity = new ServerCommandTemplate
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Category = category,
            Action = action,
            DefaultTarget = target,
            Description = description,
            CreatedByUserId = actor.Id,
            CreatedByName = ServerCommandSupport.Trim(actor.Name, 128),
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.ServerCommandTemplates.Add(entity);

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.template.created",
                actor.Id,
                actor.Name,
                "server_template",
                entity.Id.ToString(),
                JsonSerializer.Serialize(new { entity.Name, entity.Action }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("template_exists", "同名命令模板已存在。");
        }

        return ToResponse(entity);
    }

    public async Task<ServerCommandTemplateResponse> UpdateAsync(
        Guid id,
        SaveServerCommandTemplateRequest request,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var entity = await db.ServerCommandTemplates.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("命令模板");

        var (name, category, action, target, description) = Validate(request);

        entity.Name = name;
        entity.Category = category;
        entity.Action = action;
        entity.DefaultTarget = target;
        entity.Description = description;
        entity.UpdatedAt = clock.UtcNow;

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.template.updated",
                actor.Id,
                actor.Name,
                "server_template",
                entity.Id.ToString(),
                JsonSerializer.Serialize(new { entity.Name, entity.Action }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("template_exists", "同名命令模板已存在。");
        }

        return ToResponse(entity);
    }

    public async Task DeleteAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var entity = await db.ServerCommandTemplates.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("命令模板");

        db.ServerCommandTemplates.Remove(entity);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.template.deleted",
            actor.Id,
            actor.Name,
            "server_template",
            id.ToString(),
            JsonSerializer.Serialize(new { entity.Name, entity.Action }),
            actor.IpAddress,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    private static (string Name, string Category, string Action, string? Target, string? Description)
        Validate(SaveServerCommandTemplateRequest request)
    {
        var name = (request.Name ?? string.Empty).Trim();
        if (name.Length is 0 or > 80)
        {
            throw BusinessErrorException.InvalidField(
                "template_name_invalid",
                "name",
                "模板名称必须为 1 到 80 个字符。");
        }

        var category = (request.Category ?? string.Empty).Trim();
        if (category.Length is 0 or > 40)
        {
            throw BusinessErrorException.InvalidField(
                "template_category_invalid",
                "category",
                "分类必须为 1 到 40 个字符。");
        }

        var action = ServerCommandSupport.ValidateAction(request.Action);
        var target = ServerCommandSupport.Trim(request.DefaultTarget, 255);
        var description = ServerCommandSupport.Trim(request.Description, 500);

        return (name, category, action, target, description);
    }

    private static ServerCommandTemplateResponse ToResponse(ServerCommandTemplate entity)
        => new(
            entity.Id,
            entity.Name,
            entity.Category,
            entity.Action,
            entity.DefaultTarget,
            entity.Description,
            entity.CreatedByUserId,
            entity.CreatedByName,
            entity.CreatedAt,
            entity.UpdatedAt);
}
