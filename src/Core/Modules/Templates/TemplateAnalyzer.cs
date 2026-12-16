using Fluid;
using Fluid.Ast;

namespace Core.Modules.Templates;

// Recorre el árbol de una plantilla ya parseada: reúne las variables que usa (sin las locales que define la propia
// plantilla) y detecta etiquetas que el sandbox no admite (include, render y from leen archivos).
internal sealed class TemplateAnalyzer : AstVisitor
{
    private readonly HashSet<string> _paths = new(StringComparer.Ordinal);
    private readonly HashSet<string> _locals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unsupported = new(StringComparer.Ordinal);

    public static (string[] Variables, string[] UnsupportedTags) Analyze(IFluidTemplate template)
    {
        var analyzer = new TemplateAnalyzer();
        analyzer.VisitTemplate(template);
        string[] variables = analyzer._paths
            .Where(path => !analyzer._locals.Contains(path.Split('.', 2)[0]) && !TemplateVariables.IsBuiltIn(path.Split('.', 2)[0]))
            .Order(StringComparer.Ordinal)
            .ToArray();
        return (variables, analyzer._unsupported.Order(StringComparer.Ordinal).ToArray());
    }

    protected override Expression VisitMemberExpression(MemberExpression memberExpression)
    {
        if (memberExpression.Segments.Count > 0 && memberExpression.Segments[0] is IdentifierSegment root)
        {
            _paths.Add(memberExpression.Segments.Count > 1 && memberExpression.Segments[1] is IdentifierSegment member
                ? $"{root.Identifier}.{member.Identifier}"
                : root.Identifier);
        }

        return base.VisitMemberExpression(memberExpression);
    }

    protected override Statement VisitAssignStatement(AssignStatement assignStatement)
    {
        _locals.Add(assignStatement.Identifier);
        return base.VisitAssignStatement(assignStatement);
    }

    protected override Statement VisitCaptureStatement(CaptureStatement captureStatement)
    {
        _locals.Add(captureStatement.Identifier);
        return base.VisitCaptureStatement(captureStatement);
    }

    protected override Statement VisitForStatement(ForStatement forStatement)
    {
        _locals.Add(forStatement.Identifier);
        return base.VisitForStatement(forStatement);
    }

    protected override Statement VisitTableRowStatement(TableRowStatement tableRowStatement)
    {
        _locals.Add(tableRowStatement.Identifier);
        return base.VisitTableRowStatement(tableRowStatement);
    }

    protected override Statement VisitIncrementStatement(IncrementStatement incrementStatement)
    {
        _locals.Add(incrementStatement.Identifier);
        return base.VisitIncrementStatement(incrementStatement);
    }

    protected override Statement VisitDecrementStatement(DecrementStatement decrementStatement)
    {
        _locals.Add(decrementStatement.Identifier);
        return base.VisitDecrementStatement(decrementStatement);
    }

    protected override Statement VisitMacroStatement(MacroStatement macroStatement)
    {
        _locals.Add(macroStatement.Identifier);
        foreach (var argument in macroStatement.Arguments)
        {
            _locals.Add(argument.Name);
        }

        return base.VisitMacroStatement(macroStatement);
    }

    protected override Statement VisitIncludeStatement(IncludeStatement includeStatement)
    {
        _unsupported.Add("include");
        return base.VisitIncludeStatement(includeStatement);
    }

    protected override Statement VisitRenderStatement(RenderStatement renderStatement)
    {
        _unsupported.Add("render");
        return base.VisitRenderStatement(renderStatement);
    }

    protected override Statement VisitFromStatement(FromStatement fromStatement)
    {
        _unsupported.Add("from");
        return base.VisitFromStatement(fromStatement);
    }
}
