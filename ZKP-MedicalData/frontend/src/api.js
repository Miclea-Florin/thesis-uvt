import axios from 'axios';

const API_URL = 'http://localhost:5000';

const api = axios.create({
    baseURL: API_URL,
    headers: {
        'Content-Type': 'application/json',
    },
});

const proveUrl = (protocol) => {
    switch (protocol) {
        case 'groth16':   return '/api/groth16/prove';
        case 'optimised': return '/api/optimised/zkp/prove';
        default:          return '/api/zkp/prove';
    }
};

const verifyUrl = (protocol) => {
    switch (protocol) {
        case 'groth16':   return '/api/groth16/verify';
        case 'optimised': return '/api/optimised/zkp/verify';
        default:          return '/api/zkp/verify';
    }
};

export const prove = (protocol, value, threshold) =>
    api.post(proveUrl(protocol), { value: parseInt(value), threshold: parseInt(threshold) });

export const verify = (protocol, payload) =>
    api.post(verifyUrl(protocol), payload);

const SIGNED_BASE = '/api/optimised/zkp/signed';
const AUTH_BASE = '/api/optimised/zkp/authorities';

export const issueSigned = (value, metric, documentHash = null) =>
    api.post(`${SIGNED_BASE}/issue`, { value: parseInt(value), metric, documentHash });

export const proveSigned = (record, value, blindingB64, threshold, nonceB64 = null) =>
    api.post(`${SIGNED_BASE}/prove`, {
        record,
        value: parseInt(value),
        blindingB64,
        threshold: parseInt(threshold),
        nonceB64,
    });

export const verifySigned = (record, commitmentVPrime, proof, threshold, nonceB64 = null) =>
    api.post(`${SIGNED_BASE}/verify`, {
        record,
        commitmentVPrime,
        proof,
        threshold: parseInt(threshold),
        nonceB64,
    });

export const listAuthorities = () => api.get(AUTH_BASE);
export const trustAuthority = (authorityId, publicKeyB64) =>
    api.post(AUTH_BASE, { authorityId, publicKeyB64 });
export const untrustAuthority = (fingerprint) =>
    api.delete(`${AUTH_BASE}/${fingerprint}`);

export default api;
