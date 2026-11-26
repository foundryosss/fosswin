using System;

namespace Fosswin.Core
{
    public class FosswinException : Exception
    {
        public FosswinException(string message) : base(message) { }
    }

    public class CatalogError : FosswinException
    {
        public CatalogError(string message) : base(message) { }
    }

    public class ResolutionError : FosswinException
    {
        public ResolutionError(string message) : base(message) { }
    }

    public class DownloadError : FosswinException
    {
        public DownloadError(string message) : base(message) { }
    }

    public class ChecksumMismatch : FosswinException
    {
        public ChecksumMismatch(string message) : base(message) { }
    }

    public class VerificationUnavailable : FosswinException
    {
        public VerificationUnavailable(string message) : base(message) { }
    }

    public class InstallError : FosswinException
    {
        public InstallError(string message) : base(message) { }
    }

    public class UnsupportedPlatform : FosswinException
    {
        public UnsupportedPlatform(string message) : base(message) { }
    }
}
