// ------------------------------------------------------------
//
// Copyright (c) Jiří Polášek. All rights reserved.
//
// ------------------------------------------------------------

using JPSoftworks.CommandPalette.Extensions.Toolkit.Logging.Abstractions;

namespace JPSoftworks.DownloadsExtension.Helpers;

internal sealed partial class ExtensionLogSink : IExtensionLogSink, IDisposable
{
    private readonly string _logPath;
    private readonly string _fallbackPath;
    private readonly IExtensionLogSink _diagnostics;
    private readonly Lock _syncRoot = new();
    private DailyFileLogSink? _file;
    private DailyFileLogSink? _fallback;
    private bool _fileFailed;
    private bool _fallbackFailed;
    private bool _isDisposed;

    public ExtensionLogSink(string logPath, string fallbackPath, IExtensionLogSink diagnostics)
    {
        this._logPath = logPath;
        this._fallbackPath = fallbackPath;
        this._diagnostics = diagnostics;
    }

    public void Dispose()
    {
        List<ExtensionLogEntry> failures = [];
        lock (this._syncRoot)
        {
            if (this._isDisposed)
            {
                return;
            }

            try
            {
                this._file?.Dispose();
            }
            catch (Exception ex)
            {
                var failure = Failure("Cannot close log", ex);
                failures.Add(failure);
                this.WriteFallback(failure, failures);
            }

            try
            {
                this._fallback?.Dispose();
            }
            catch (Exception ex)
            {
                failures.Add(Failure("Cannot close fallback log", ex));
            }

            this._isDisposed = true;
        }

        foreach (var failure in failures)
        {
            this.WriteDiagnostics(failure);
        }
    }

    public void Write(ExtensionLogEntry entry)
    {
        List<ExtensionLogEntry> failures = [];
        lock (this._syncRoot)
        {
            if (this._isDisposed)
            {
                return;
            }

            if (entry.Exception is { } exception)
            {
                entry = new(
                    entry.Timestamp, entry.Level, entry.Category, entry.EventId,
                    $"{entry.Message} {ExceptionDiagnostics.Format(exception)}");
            }

            try
            {
                (this._file ??= new(this._logPath)).Write(entry);
                this._fileFailed = false;
            }
            catch (Exception ex)
            {
                if (!this._fileFailed)
                {
                    this._fileFailed = true;
                    var failure = Failure("Cannot write log; using fallback", ex);
                    failures.Add(failure);
                    this.WriteFallback(failure, failures);
                }

                this.WriteFallback(entry, failures);
            }
        }

        foreach (var failure in failures)
        {
            this.WriteDiagnostics(failure);
        }

        this.WriteDiagnostics(entry);
    }

    private void WriteFallback(ExtensionLogEntry entry, List<ExtensionLogEntry> failures)
    {
        try
        {
            (this._fallback ??= new(this._fallbackPath)).Write(entry);
            this._fallbackFailed = false;
        }
        catch (Exception ex)
        {
            if (!this._fallbackFailed)
            {
                this._fallbackFailed = true;
                failures.Add(Failure("Cannot write fallback log", ex));
            }
        }
    }

    private void WriteDiagnostics(ExtensionLogEntry entry)
    {
        try
        {
            this._diagnostics.Write(entry);
        }
        catch
        {
            // A disconnected diagnostic sink must not interrupt file logging or shutdown.
        }
    }

    private static ExtensionLogEntry Failure(string message, Exception exception)
    {
        return new(
            DateTimeOffset.Now, ExtensionLogLevel.Error, nameof(ExtensionLogSink), 0,
            $"{message} {ExceptionDiagnostics.Format(exception)}");
    }
}
