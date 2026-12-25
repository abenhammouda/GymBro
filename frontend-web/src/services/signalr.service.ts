import * as signalR from '@microsoft/signalr';
import { API_URL, getFreshToken } from './session';

class SignalRService {
    private connection: signalR.HubConnection | null = null;
    private isConnecting = false;
    private joined = new Set<number>();

    async connect(): Promise<void> {
        // If already connected or connecting, don't try again
        if (this.connection?.state === signalR.HubConnectionState.Connected) {
            console.log('SignalR already connected');
            return;
        }

        if (this.isConnecting) {
            console.log('SignalR connection already in progress');
            return;
        }

        this.isConnecting = true;

        try {
            // Disconnect existing connection if any
            if (this.connection) {
                await this.connection.stop();
                this.connection = null;
            }

            this.connection = new signalR.HubConnectionBuilder()
                .withUrl(`${API_URL}/hubs/message`, {
                    accessTokenFactory: getFreshToken, // jeton renouvelé aussi à la reconnexion
                    skipNegotiation: false,
                    transport: signalR.HttpTransportType.WebSockets | signalR.HttpTransportType.ServerSentEvents | signalR.HttpTransportType.LongPolling
                })
                .withAutomaticReconnect()
                .configureLogging(signalR.LogLevel.Debug)
                .build();

            this.connection.onreconnecting(() => {
                console.log('SignalR reconnecting...');
            });

            this.connection.onreconnected(() => {
                console.log('SignalR reconnected');
                // Le serveur voit une nouvelle connexion : il faut rouvrir la conversation.
                this.joined.forEach((id) => {
                    this.joinConversation(id).catch((error) => console.error('SignalR rejoin error:', error));
                });
            });

            // Handle errors from server
            this.connection.on('Error', (errorMessage: string) => {
                console.error('SignalR server error:', errorMessage);
            });

            this.connection.onclose(() => {
                console.log('SignalR connection closed');
                this.isConnecting = false;
            });

            await this.connection.start();
            console.log('SignalR connected');
        } catch (error) {
            console.error('SignalR connection error:', error);
            this.connection = null;
            throw error;
        } finally {
            this.isConnecting = false;
        }
    }

    async disconnect(): Promise<void> {
        this.joined.clear();
        if (this.connection) {
            await this.connection.stop();
            this.connection = null;
        }
    }

    on(eventName: string, callback: (...args: any[]) => void): void {
        this.connection?.on(eventName, callback);
    }

    off(eventName: string, callback: (...args: any[]) => void): void {
        this.connection?.off(eventName, callback);
    }

    async invoke(methodName: string, ...args: any[]): Promise<any> {
        if (!this.connection || this.connection.state !== signalR.HubConnectionState.Connected) {
            throw new Error('SignalR not connected');
        }
        return await this.connection.invoke(methodName, ...args);
    }

    async joinConversation(conversationId: number): Promise<void> {
        await this.invoke('JoinConversation', conversationId);
        this.joined.add(conversationId);
    }

    async leaveConversation(conversationId: number): Promise<void> {
        this.joined.delete(conversationId);
        await this.invoke('LeaveConversation', conversationId);
    }

    async sendMessage(conversationId: number, messageText: string): Promise<void> {
        await this.invoke('SendMessage', conversationId, messageText);
    }

    async markAsRead(messageId: number): Promise<void> {
        await this.invoke('MarkAsRead', messageId);
    }

    async userTyping(conversationId: number): Promise<void> {
        await this.invoke('UserTyping', conversationId);
    }

    isConnected(): boolean {
        return this.connection?.state === signalR.HubConnectionState.Connected;
    }
}

export default new SignalRService();
