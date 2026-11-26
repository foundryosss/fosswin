"""Exception hierarchy for fosswin."""


class FosswinError(Exception):
    """Base class for all fosswin errors."""


class CatalogError(FosswinError):
    """A catalog entry is missing, malformed, or invalid."""


class ResolutionError(FosswinError):
    """A package asset could not be resolved (release or asset not found)."""


class DownloadError(FosswinError):
    """A download failed."""


class ChecksumMismatch(FosswinError):
    """A downloaded file does not match the expected SHA-256."""


class VerificationUnavailable(FosswinError):
    """No checksum is available for an asset and unverified installs were not allowed."""


class InstallError(FosswinError):
    """An installer step failed."""


class UnsupportedPlatform(FosswinError):
    """The requested operation is not supported on this platform."""
