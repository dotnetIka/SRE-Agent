import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';

export interface ServiceLogEntry {
    timestamp: string;
    level: string;
    message: string;
}

export interface ServiceState {
    name: string;
    ownerTeam: string;
    isHealthy: boolean;
    currentVersion: string;
    lastRestartUtc: string;
    logs: ServiceLogEntry[];
}

export interface AgentMessageDto {
    author: string;
    content: string;
    timestamp: string;
}

export interface PendingInvocationDto {
    id: string;
    functionName: string;
    arguments: string;
    reason: string;
    severity: string;
    approved: boolean;
    denied: boolean;
    requestedAt: string;
}

export interface AgentRunResponse {
    sessionId: string;
    messages: AgentMessageDto[];
    pendingApprovals: PendingInvocationDto[];
    completed: boolean;
}

export interface AlertSessionRequest {
    prompt: string;
    multiAgent: boolean;
    approvedRequestIds?: string[];
}

@Injectable({ providedIn: 'root' })
export class ApiService {
    private readonly baseUrl = '/api';

    constructor(private readonly http: HttpClient) { }

    getSystemStatus(): Observable<ServiceState[]> {
        return this.http.get<ServiceState[]>(`${this.baseUrl}/system/status`);
    }

    startSession(request: AlertSessionRequest): Observable<AgentRunResponse> {
        return this.http.post<AgentRunResponse>(`${this.baseUrl}/sessions`, request);
    }

    resumeSession(sessionId: string, approvedRequestIds: string[]): Observable<AgentRunResponse> {
        return this.http.post<AgentRunResponse>(`${this.baseUrl}/sessions/${sessionId}/resume`, {
            approvedRequestIds
        });
    }
}

