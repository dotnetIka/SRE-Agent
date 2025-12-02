import { CommonModule } from '@angular/common';
import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, AgentMessageDto, AgentRunResponse, PendingInvocationDto, ServiceState } from './api.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss'
})
export class AppComponent {
  statuses: ServiceState[] = [];
  messages: AgentMessageDto[] = [];
  pendingApprovals: PendingInvocationDto[] = [];
  sessionId?: string;

  prompt = 'ALERT: PaymentService is responding with 503 errors.';
  multiAgent = true;
  isLoading = false;
  errorMessage = '';

  constructor(private readonly api: ApiService) {
    this.refreshStatus();
  }

  refreshStatus(): void {
    this.api.getSystemStatus().subscribe({
      next: status => (this.statuses = status),
      error: () => (this.errorMessage = 'Failed to load system status.')
    });
  }

  sendAlert(): void {
    if (!this.prompt.trim()) {
      return;
    }

    this.errorMessage = '';
    this.isLoading = true;
    this.api
      .startSession({ prompt: this.prompt.trim(), multiAgent: this.multiAgent })
      .subscribe({
        next: response => this.applyRun(response),
        error: () => {
          this.errorMessage = 'Failed to launch the agent.';
          this.isLoading = false;
        }
      });
  }

  approveRequest(pendingId: string): void {
    if (!this.sessionId) {
      return;
    }

    this.errorMessage = '';
    this.isLoading = true;
    this.api
      .resumeSession(this.sessionId, [pendingId])
      .subscribe({
        next: response => this.applyRun(response),
        error: () => {
          this.errorMessage = 'Approval failed.';
          this.isLoading = false;
        }
      });
  }

  approveAll(): void {
    if (!this.sessionId || this.pendingApprovals.length === 0) {
      return;
    }

    const ids = this.pendingApprovals.map(p => p.id);
    this.approveRequestBatch(ids);
  }

  trackMessage(index: number, message: AgentMessageDto): string {
    return `${index}-${message.timestamp}`;
  }

  private approveRequestBatch(ids: string[]): void {
    if (!this.sessionId) {
      return;
    }

    this.errorMessage = '';
    this.isLoading = true;
    this.api
      .resumeSession(this.sessionId, ids)
      .subscribe({
        next: response => this.applyRun(response),
        error: () => {
          this.errorMessage = 'Could not resume the session.';
          this.isLoading = false;
        }
      });
  }

  private applyRun(response: AgentRunResponse): void {
    this.sessionId = response.sessionId;
    this.messages = response.messages;
    this.pendingApprovals = response.pendingApprovals.filter(p => !p.approved && !p.denied);
    this.isLoading = false;
    if (response.pendingApprovals.length === 0) {
      this.refreshStatus();
    }
  }
}
