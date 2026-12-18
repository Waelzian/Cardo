namespace Cardo.Apps.Infrastructure;

public sealed partial class AppPackageValidator
{
    private static IEnumerable<string> EnumerateStrings(AppPackageManifest manifest)
    {
        foreach (var container in manifest.Spec.Containers)
        {
            foreach (var value in container.Command.Concat(container.Args))
            {
                yield return value;
            }

            foreach (var env in container.Env)
            {
                if (env.Value is not null)
                {
                    yield return env.Value;
                }

                if (!string.IsNullOrEmpty(env.FromParameter))
                {
                    yield return $"${{param:{env.FromParameter}}}";
                }
            }

            if (container.Registry is { } registry)
            {
                if (registry.Server is not null)
                {
                    yield return registry.Server;
                }

                if (registry.Username is not null)
                {
                    yield return registry.Username;
                }
            }

            foreach (var file in container.Files)
            {
                yield return file.Content;
            }

            foreach (var extraHost in container.ExtraHosts)
            {
                if (extraHost is not null)
                {
                    yield return extraHost;
                }
            }

            if (container.HealthCheck is { } health)
            {
                foreach (var value in health.Command)
                {
                    yield return value;
                }

                if (health.Url is not null)
                {
                    yield return health.Url;
                }
            }
        }

        foreach (var process in manifest.Spec.Processes)
        {
            yield return process.Command;
            foreach (var value in process.Args)
            {
                yield return value;
            }

            if (process.WorkingDir is not null)
            {
                yield return process.WorkingDir;
            }

            if (process.ArtifactUrl is not null)
            {
                yield return process.ArtifactUrl;
            }

            foreach (var env in process.Env)
            {
                if (env.Value is not null)
                {
                    yield return env.Value;
                }

                if (!string.IsNullOrEmpty(env.FromParameter))
                {
                    yield return $"${{param:{env.FromParameter}}}";
                }
            }

            if (process.User is not null)
            {
                yield return process.User;
            }

            if (process.ExecReload is not null)
            {
                yield return process.ExecReload;
            }

            foreach (var file in process.Files)
            {
                yield return file.Content;
            }

            if (process.HealthCheck is { } health)
            {
                foreach (var value in health.Command)
                {
                    yield return value;
                }

                if (health.Url is not null)
                {
                    yield return health.Url;
                }
            }
        }

        foreach (var value in manifest.Spec.Hooks.PostStart.Concat(manifest.Spec.Hooks.PreStop))
        {
            yield return value;
        }
    }
}
