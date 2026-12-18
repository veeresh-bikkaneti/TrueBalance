import { Component, type ReactNode } from 'react';

interface Props {
  children: ReactNode;
}

interface State {
  message: string | null;
}

/**
 * Catches a screen that throws while drawing itself, so one broken screen shows a panel
 * with a way out instead of leaving the window empty. It keeps the message and nothing
 * else: no props, no screen data, and nothing goes to a log.
 */
export class ErrorBoundary extends Component<Props, State> {
  state: State = { message: null };

  static getDerivedStateFromError(error: unknown): State {
    return { message: error instanceof Error ? error.message : 'Something went wrong.' };
  }

  componentDidMount() {
    window.addEventListener('hashchange', this.tryAgain);
  }

  componentWillUnmount() {
    window.removeEventListener('hashchange', this.tryAgain);
  }

  /** Going to another address is the moment to draw again. */
  private tryAgain = () => {
    if (this.state.message !== null) this.setState({ message: null });
  };

  render() {
    const { message } = this.state;
    if (message === null) return this.props.children;
    return (
      <div className="panel" role="alert" style={{ margin: 24 }}>
        <h2>This screen could not load.</h2>
        <p>Your books are safe on this PC.</p>
        <p className="muted mono">{message}</p>
        <p>
          <a href="#/">Go to Home</a>
        </p>
      </div>
    );
  }
}
