import * as signalR from '@microsoft/signalr';
import { API_URL, getFreshToken } from './session';

/* eslint-disable-next-line @typescript-eslint/no-explicit-any -- le contenu dépend de l'événement */
type Handler = (...args: any[]) => void;

/**
 * Une seule connexion pour toute l'application. L'API envoie à chacun les messages de ses conversations,
 * même fermées. « Reconnected » est émis ici : les messages manqués pendant la coupure sont à recharger.
 */
class SignalRService {
    private connection: signalR.HubConnection | null = null;
    private starting: Promise<void> | null = null;
    private retry: number | undefined;
    private readonly handlers = new Map<string, Set<Handler>>();

    /** Sans effet si déjà connecté. Un échec est retenté toutes les 15 s jusqu'à disconnect(). */
    connect(): Promise<void> {
        if (this.connection?.state === signalR.HubConnectionState.Connected
            || this.connection?.state === signalR.HubConnectionState.Reconnecting) return Promise.resolve();
        this.starting ??= this.start().finally(() => { this.starting = null; });
        return this.starting;
    }

    private async start(): Promise<void> {
        window.clearTimeout(this.retry);
        const connection = new signalR.HubConnectionBuilder()
            .withUrl(`${API_URL}/hubs/message`, { accessTokenFactory: getFreshToken }) // jeton renouvelé aussi à la reconnexion
            // Sans fin : un ordinateur en veille ou un téléphone verrouillé se reconnecte au réveil.
            .withAutomaticReconnect({ nextRetryDelayInMilliseconds: ({ previousRetryCount }) => Math.min(2000 * previousRetryCount, 15000) })
            .configureLogging(signalR.LogLevel.Warning)
            .build();
        this.connection = connection;
        this.handlers.forEach((set, event) => set.forEach((handler) => connection.on(event, handler)));
        connection.on('Error', (message: string) => console.error('SignalR:', message));
        connection.onreconnected(() => this.emit('Reconnected'));

        try {
            await connection.start();
        } catch {
            if (this.connection !== connection) return; // déconnecté entre-temps
            this.connection = null;
            this.retry = window.setTimeout(() => {
                this.connect().then(() => { if (this.isConnected()) this.emit('Reconnected'); });
            }, 15000);
        }
    }

    async disconnect(): Promise<void> {
        window.clearTimeout(this.retry);
        const connection = this.connection;
        this.connection = null;
        this.starting = null;
        await connection?.stop();
    }

    /** Utilisable avant connect(). Renvoie de quoi arrêter l'écoute. */
    on(event: string, handler: Handler): () => void {
        if (!this.handlers.has(event)) this.handlers.set(event, new Set());
        this.handlers.get(event)!.add(handler);
        this.connection?.on(event, handler);
        return () => {
            this.handlers.get(event)?.delete(handler);
            this.connection?.off(event, handler);
        };
    }

    private emit(event: string) {
        this.handlers.get(event)?.forEach((handler) => handler());
    }

    isConnected(): boolean {
        return this.connection?.state === signalR.HubConnectionState.Connected;
    }
}

export default new SignalRService();
