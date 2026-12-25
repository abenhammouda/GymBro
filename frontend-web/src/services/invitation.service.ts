import axios from 'axios';
import api from './api';

/** Invitations d'adhérents (B-011). */

export type InvitationStatus = 'Pending' | 'Expired' | 'Canceled' | 'Declined' | 'Accepted';

export interface Invitation {
    invitationId: number;
    firstName: string;
    email?: string;
    status: InvitationStatus;
    createdAt: string;
    expiresAt: string;
}

export interface CreateInvitationRequest {
    firstName: string;
    email?: string;
    message?: string;
    startDate?: string;
    plannedEndDate?: string;
}

export interface CreatedInvitation extends Invitation {
    token: string;
    emailSent: boolean;
}

export interface InvitationDetails {
    status: InvitationStatus;
    firstName: string;
    email?: string;
    message?: string;
    expiresAt: string;
    plannedEndDate?: string;
    coachId?: number;
    coachName?: string;
    coachSpecialization?: string;
    coachPicture?: string;
}

export interface SharingChoices {
    shareMeasures: boolean;
    shareSessions: boolean;
    sharePhotos: boolean;
}

export interface MyRelation {
    coachClientId: number;
    coachId: number;
    coachName: string;
    status: string;
}

/** Message de l'API s'il y en a un, sinon une phrase simple. */
export const invitationError = (error: unknown): string => {
    if (!axios.isAxiosError(error) || !error.response) return 'Le serveur ne répond pas. Vérifie ta connexion et réessaie.';
    return error.response.data?.message ?? 'Une erreur est survenue. Réessaie dans un instant.';
};

export const invitationErrorCode = (error: unknown): string | undefined =>
    axios.isAxiosError(error) ? error.response?.data?.code : undefined;

export const invitationLink = (token: string) => `${window.location.origin}/invitation/${token}`;

export const invitationService = {
    create: async (data: CreateInvitationRequest) => (await api.post<CreatedInvitation>('/invitations', data)).data,
    getMine: async () => (await api.get<Invitation[]>('/invitations')).data,
    cancel: async (id: number) => { await api.delete(`/invitations/${id}`); },
    getByToken: async (token: string) =>
        (await api.get<InvitationDetails>(`/invitations/by-token/${encodeURIComponent(token)}`)).data,
    decline: async (token: string) => { await api.post('/invitations/decline', { token }); },
    accept: async (token: string, endCurrentCoach: boolean, sharing: SharingChoices) => {
        await api.post('/invitations/accept', { token, endCurrentCoach, ...sharing });
    },
    /** Relations de l'adhérent connecté, passées et en cours. */
    getMyRelations: async () => (await api.get<MyRelation[]>('/coachclients')).data,
};
