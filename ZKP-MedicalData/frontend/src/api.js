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

export default api;
