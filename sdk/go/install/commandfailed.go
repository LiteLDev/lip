package install

// CommandFailedError is CommandFailedException: a hook command that could
// not be started or exited with a non-zero code. Error() is the message for
// the user; Command, Dir and ExitCode are the details of the full report.
type CommandFailedError struct {
	Msg      string
	Command  string
	Dir      string
	ExitCode *int // nil when the command could not be started
	Err      error
}

func (e *CommandFailedError) Error() string { return e.Msg }
func (e *CommandFailedError) Unwrap() error { return e.Err }
