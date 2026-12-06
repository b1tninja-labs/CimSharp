# Security policy

CimSharp is private and unpublished: there is no released version and no supported version.

If you find a vulnerability in the code (for example a memory-safety problem in the interop layer, which calls native
code through function pointers), report it to the repository owner privately, through GitHub's private vulnerability
reporting on this repository if it is enabled, or directly. Do not open a public issue for it.

If the repository is made public, enable private vulnerability reporting first and update this file to say so.

Scope notes: the library only calls Windows' own `Mi.dll`; it does not elevate, listen on a network port, or load
other code. The tests and the sample are read-only against WMI.
